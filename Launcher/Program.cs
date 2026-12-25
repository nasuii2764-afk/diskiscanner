using System.Diagnostics;
using System.ComponentModel;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DiskiscannerHelper;

internal static partial class Program
{
    private const string ServiceName = "diskiscanner-helper";
    internal const string HelperVersion = "1.4.0";
    internal const int ProtocolVersion = 5;
    internal static readonly string[] DefaultCapabilities = ["ocr-scan", "packet-capture"];
    private const int HelperPort = 22355;
    private const string ProtocolName = "diskiscanner";
    private const string ManifestPath = "/downloads/diskiscanner/manifest.json";
    private const int PackageDownloadMaxAttempts = 5;
    private const int DownloadProgressIntervalMs = 300;
    internal const int MaxWebSocketMessageBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var lifecycle = await HelperInstallationManager.PrepareAsync(args);
            return lifecycle.Exit ? 0 : await RunAsync(lifecycle.Arguments);
        }
        catch (Exception ex)
        {
            if (HelperInstallationManager.TryRollbackPendingUpdate())
            {
                return 1;
            }
            var error = HelperErrors.FromException(ex, "startup");
            ShowStartupError(error);
            return 1;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        var launchOrigin = TryReadLaunchOrigin(args);
        try
        {
            RegisterProtocol();
        }
        catch (Exception ex)
        {
            var warning = new HelperFailureException(
                "protocol_registration_failed",
                "startup",
                "스캔 도우미 시작 프로토콜을 등록하지 못했습니다",
                ex.Message,
                "현재 사용자의 레지스트리 권한을 확인하세요. Helper를 직접 실행한 뒤 웹 페이지로 돌아가 다시 연결할 수도 있습니다.",
                retryable: true,
                innerException: ex);
            ShowStartupError(HelperErrors.FromException(warning, "startup"));
        }

        using var mutex = new Mutex(initiallyOwned: true, "Local\\DiskiscannerHelper", out var ownsMutex);
        if (!ownsMutex)
        {
            return 0;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        using var server = new HelperServer(launchOrigin);
        await server.RunAsync(cts.Token);
        return 0;
    }

    private static void ShowStartupError(HelperErrorMessage error)
    {
        var text = $"{error.Message}\n\n해결 방법: {error.Remedy}\n진단 번호: {error.DiagnosticId}\n로그: {HelperLog.DirectoryPath}";
        try
        {
            MessageBox(IntPtr.Zero, text, error.Title, 0x10);
        }
        catch
        {
            Console.Error.WriteLine(text);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    private static string? TryReadLaunchOrigin(string[] args)
    {
        if (args.Length == 0 || !Uri.TryCreate(args[0], UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (!uri.Scheme.Equals(ProtocolName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in query)
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0].Equals("origin", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[1]);
            }
        }

        return null;
    }

    private static void RegisterProtocol()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        try
        {
            using var root = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProtocolName}");
            root?.SetValue("", "URL:Diskiscanner Protocol");
            root?.SetValue("URL Protocol", "");
            using var command = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProtocolName}\shell\open\command");
            command?.SetValue("", $"\"{exe}\" \"%1\"");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new HelperFailureException(
                "protocol_registration_failed",
                "startup",
                "스캔 도우미 시작 프로토콜을 등록하지 못했습니다",
                "Windows가 Helper의 diskiscanner 시작 프로토콜 등록을 허용하지 않습니다.",
                "Helper를 직접 실행할 수 있습니다. 웹 페이지에서 자동으로 실행되게 하려면 계정 레지스트리 정책을 확인하세요.",
                retryable: false,
                innerException: ex);
        }
    }

    internal sealed class HelperServer : IDisposable
    {
        private readonly HttpClient _http = HelperSecurity.CreateTrustedHttpClient();
        private readonly HttpListener _listener = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> _tokens = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, BrowserSession> _sessions = new();
        private readonly SemaphoreSlim _ensureGate = new(1, 1);
        private readonly HelperStorageManager _storage = new();
        private readonly CaptureProcessManager _capture;
        private readonly int _port;
        private readonly Func<Uri>? _manifestUrlOverride;
        private ScannerManifest? _manifest;
        private ScannerPackage? _selectedPackage;
        private HelperEnvironmentSnapshot? _environment;
        private string? _entryPath;
        private string? _activeVersion;
        private string? _activePackageId;
        private string? _activePackageMode;
        private string? _launchOrigin;
        private int _activeOcrScans;
        private bool _disposed;

        public HelperServer(string? launchOrigin)
            : this(launchOrigin, HelperPort, null, null)
        {
        }

        internal HelperServer(
            string? launchOrigin,
            int port,
            CaptureManagerOptions? captureOptions = null,
            Func<Uri>? manifestUrlOverride = null)
        {
            _port = port > 0 ? port : throw new ArgumentOutOfRangeException(nameof(port));
            _manifestUrlOverride = manifestUrlOverride;
            var active = _storage.LoadActiveRuntime();
            if (active is not null)
            {
                _activeVersion = active.Version;
                _activePackageId = active.PackageId;
                _activePackageMode = active.PackageMode;
                _entryPath = active.EntryPath;
            }
            if (IsAllowedOrigin(launchOrigin))
            {
                _launchOrigin = launchOrigin;
            }

            var effectiveCaptureOptions = captureOptions is null
                ? new CaptureManagerOptions
                {
                    ResolveManifestUrl = ResolveCaptureManifestUrl,
                }
                : new CaptureManagerOptions
                {
                    CaptureRoot = captureOptions.CaptureRoot,
                    ResolveManifestUrl = captureOptions.ResolveManifestUrl ?? ResolveCaptureManifestUrl,
                    HttpClient = captureOptions.HttpClient,
                    SystemInfoProvider = captureOptions.SystemInfoProvider,
                    ProcessLauncher = captureOptions.ProcessLauncher,
                    Clock = captureOptions.Clock,
                    LeaseInterval = captureOptions.LeaseInterval,
                    StatusPollInterval = captureOptions.StatusPollInterval,
                    GracefulStopTimeout = captureOptions.GracefulStopTimeout,
                    TaskRetentionAge = captureOptions.TaskRetentionAge,
                    MaxRetainedTaskDirectories = captureOptions.MaxRetainedTaskDirectories,
                    HelperVersionOverride = captureOptions.HelperVersionOverride,
                };

            _capture = new CaptureProcessManager(effectiveCaptureOptions);
            _capture.OnStatus = (payload, ct) => BroadcastCaptureEventAsync("capture_status", payload, ct);
            _capture.OnSnapshot = (payload, ct) => BroadcastCaptureEventAsync("capture_snapshot", payload, ct);
            _capture.OnError = (payload, ct) => BroadcastCaptureEventAsync("capture_error", payload, ct);
        }

        internal CaptureProcessManager Capture => _capture;
        public bool IsCaptureActive => _capture.IsCaptureActive;
        public bool IsOcrScanActive => Volatile.Read(ref _activeOcrScans) > 0;

        internal void IncrementOcrScan() => Interlocked.Increment(ref _activeOcrScans);

        internal void DecrementOcrScan() => Interlocked.Decrement(ref _activeOcrScans);

        internal IDisposable SimulateActiveOcrScanForTesting()
        {
            IncrementOcrScan();
            return new OcrScanTestLease(this);
        }

        public async Task RunAsync(CancellationToken token)
        {
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            HelperInstallationManager.CompletePendingUpdate();
            while (!token.IsCancellationRequested)
            {
                var context = await _listener.GetContextAsync().WaitAsync(token);
                _ = Task.Run(() => HandleContextAsync(context, token), token);
            }
        }

        private async Task HandleContextAsync(HttpListenerContext context, CancellationToken token)
        {
            var origin = context.Request.Headers["Origin"];
            AddCorsHeaders(context.Response, origin);
            try
            {
                if (context.Request.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = IsAllowedOrigin(origin) ? 204 : 403;
                    context.Response.Close();
                    return;
                }

                var path = context.Request.Url?.AbsolutePath ?? "/";
                if (context.Request.IsWebSocketRequest && path.StartsWith("/ws/", StringComparison.OrdinalIgnoreCase))
                {
                    await HandleWebSocketAsync(context, token);
                    return;
                }

                if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase) && path == "/")
                {
                    if (!string.IsNullOrWhiteSpace(origin) && !IsAllowedOrigin(origin))
                    {
                        await SendTextAsync(context.Response, 403, "Bad Origin", token);
                        return;
                    }
                    await SendJsonAsync(context.Response, 200, HelperInfo(), token);
                    return;
                }

                if (context.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase) && path == "/token")
                {
                    await HandleTokenAsync(context, origin, token);
                    return;
                }

                context.Response.StatusCode = 404;
                context.Response.Close();
            }
            catch (Exception ex)
            {
                if (context.Response.OutputStream.CanWrite)
                {
                    await SendTextAsync(context.Response, 500, ex.Message, token);
                }
            }
        }

        private async Task HandleTokenAsync(HttpListenerContext context, string? originHeader, CancellationToken token)
        {
            var origin = originHeader;
            if (string.IsNullOrWhiteSpace(origin))
            {
                using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
                var body = await reader.ReadToEndAsync(token);
                try
                {
                    origin = JsonSerializer.Deserialize(body, HelperJsonContext.Default.TokenRequest)?.Origin;
                }
                catch
                {
                }
            }

            if (!IsAllowedOrigin(origin))
            {
                await SendTextAsync(context.Response, 403, "Bad Origin", token);
                return;
            }

            _launchOrigin = origin;
            var tokenValue = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var now = DateTimeOffset.Now;
            foreach (var expiredToken in _tokens.Where(pair => pair.Value < now).Select(pair => pair.Key))
            {
                _tokens.TryRemove(expiredToken, out _);
            }

            _tokens[tokenValue] = now.AddMinutes(5);
            await SendJsonAsync(context.Response, 200, new TokenResponse { Token = tokenValue }, token);
        }

        private async Task HandleWebSocketAsync(HttpListenerContext context, CancellationToken token)
        {
            var tokenValue = context.Request.Url?.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (string.IsNullOrWhiteSpace(tokenValue)
                || !_tokens.TryRemove(tokenValue, out var expires)
                || expires < DateTimeOffset.Now)
            {
                context.Response.StatusCode = 403;
                context.Response.Close();
                return;
            }

            var wsContext = await context.AcceptWebSocketAsync(null);
            var sessionId = Guid.NewGuid();
            await using var session = new BrowserSession(this, wsContext.WebSocket);
            _sessions[sessionId] = session;
            try
            {
                await session.RunAsync(token);
            }
            finally
            {
                _sessions.TryRemove(sessionId, out _);
            }
        }

        private async Task BroadcastCaptureEventAsync(string cmd, object payload, CancellationToken token)
        {
            foreach (var session in _sessions.Values)
            {
                await session.TrySendEventAsync(cmd, payload, token);
            }
        }

        private HelperInfoResponse HelperInfo()
        {
            return new HelperInfoResponse
            {
                Service = ServiceName,
                Version = HelperVersion,
                ProtocolVersion = ProtocolVersion,
                Capabilities = [.. DefaultCapabilities],
                Scanner = CurrentScannerState(),
                Capture = CurrentCaptureState(),
                HelperUpdate = HelperInstallationManager.CurrentPendingUpdate(),
            };
        }

        public CaptureState CurrentCaptureState()
        {
            return _capture.CurrentState();
        }

        public Task ShutdownCaptureAsync()
        {
            return _capture.ShutdownAsync();
        }

        public ScannerState CurrentScannerState()
        {
            return new ScannerState
            {
                Version = _activeVersion ?? _manifest?.ScannerVersion,
                Installed = !string.IsNullOrWhiteSpace(_entryPath) && File.Exists(_entryPath),
                Entry = _entryPath,
                PackageId = _activePackageId ?? _selectedPackage?.Id,
                PackageMode = _activePackageMode ?? _selectedPackage?.Mode,
                DesktopRuntimeAvailable = _environment?.DesktopRuntimeAvailable
            };
        }

        public HelperStorageSnapshot CurrentStorageInfo()
        {
            return _storage.Inspect(_activeVersion, _activePackageId);
        }

        public HelperStorageCleanupResult CleanupStorage()
        {
            return _storage.Cleanup(_activeVersion, _activePackageId);
        }

        public void MarkScannerActive()
        {
            if (_manifest is null || _selectedPackage is null)
            {
                throw new InvalidOperationException("Scanner manifest and package selection are unavailable.");
            }
            var active = _storage.SaveActiveRuntime(
                _manifest.ScannerVersion,
                _selectedPackage.Id,
                _selectedPackage.Mode,
                _selectedPackage.Entry);
            _activeVersion = active.Version;
            _activePackageId = active.PackageId;
            _activePackageMode = active.PackageMode;
            _entryPath = active.EntryPath;
        }

        public Uri ResolveHelperManifestUrl()
        {
            return new Uri(ResolveManifestUrl(), "helper-manifest.json");
        }

        public Uri ResolveCaptureManifestUrl()
        {
            return new Uri(ResolveManifestUrl(), "capture-manifest.json");
        }

        public async Task EnsureScannerAsync(
            Func<LauncherProgress, CancellationToken, Task> report,
            CancellationToken token,
            bool forceRepair = false,
            bool forceSelfContained = false)
        {
            await _ensureGate.WaitAsync(token);
            try
            {
                await report(new LauncherProgress { Stage = "manifest", Message = "Diskiscanner 버전 목록을 가져오는 중입니다..." }, token);
                var manifestUrl = ResolveManifestUrl();
                ScannerManifest manifest;
                try
                {
                    manifest = await DownloadManifestAsync(manifestUrl, token)
                        ?? throw new InvalidDataException("Scanner manifest is empty.");
                    HelperSecurity.ValidateManifest(manifest, manifestUrl, Version.Parse(HelperVersion));
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not HelperFailureException)
                {
                    throw new HelperFailureException(
                        ex is HttpRequestException ? "manifest_unreachable" : "manifest_invalid",
                        "manifest",
                        ex is HttpRequestException ? "Diskiscanner 버전 정보를 가져올 수 없습니다" : "Diskiscanner 버전 정보가 올바르지 않습니다",
                        ex.Message,
                        ex is HttpRequestException ? "네트워크를 확인한 뒤 다시 시도하세요." : "Helper를 업데이트하세요. 문제가 계속되면 로그를 여세요.",
                        retryable: true,
                        innerException: ex);
                }

                _manifest = manifest;

                var environment = HelperPlatform.Inspect(manifest);
                _environment = environment;
                var runtimeRoot = RuntimeRootDirectory();
                var packageRoot = PackageCacheDirectory();
                HelperPlatform.EnsureWritableDirectory(runtimeRoot);
                HelperPlatform.EnsureWritableDirectory(packageRoot);
                var selection = forceSelfContained && manifest.SchemaVersion == 2
                    ? new PackageSelection(
                        manifest.Packages.Single(package => package.Mode.Equals(ScannerPackageModes.SelfContained, StringComparison.OrdinalIgnoreCase)),
                        "desktop-runtime-disappeared")
                    : HelperPlatform.SelectPackage(manifest, environment);
                var package = selection.Package;
                _selectedPackage = package;
                var installRelative = Path.Combine(manifest.ScannerVersion, package.Id);
                var installDir = HelperSecurity.ResolvePathWithinRoot(runtimeRoot, installRelative);
                var entryPath = HelperSecurity.ResolvePathWithinRoot(installDir, package.Entry);
                var packagePath = HelperSecurity.ResolvePathWithinRoot(
                    packageRoot,
                    $"scanner-{manifest.ScannerVersion}-{package.Id}.zip");

                var selectionMessage = selection.Reason == "desktop-runtime-missing"
                    ? ".NET 8 Desktop Runtime이 없어 호환 패키지를 사용합니다. .NET을 설치할 필요가 없습니다."
                    : selection.Reason == "desktop-runtime-disappeared"
                        ? ".NET 8을 시작 전에 사용할 수 없어 호환 패키지로 자동 전환합니다."
                    : selection.Reason == "desktop-runtime-available"
                        ? ".NET 8 Desktop Runtime을 찾아 간소 패키지를 사용합니다."
                        : "호환되는 이전 Diskiscanner 패키지를 사용합니다.";
                await report(new LauncherProgress
                {
                    Stage = "select",
                    Message = selectionMessage,
                    Version = manifest.ScannerVersion,
                    PackageId = package.Id,
                    PackageMode = package.Mode,
                    SelectionReason = selection.Reason,
                    TotalBytes = package.Size,
                    RequiredBytes = checked(package.Size + package.ExpandedSize + 100L * 1024 * 1024)
                }, token);

                if (forceRepair)
                {
                    SafeDelete(packagePath);
                    SafeDelete(packagePath + ".download");
                    if (Directory.Exists(installDir))
                    {
                        Directory.Delete(installDir, recursive: true);
                    }
                }

                if (File.Exists(entryPath) && (manifest.SchemaVersion >= 3 || File.Exists(packagePath)))
                {
                    try
                    {
                        if (manifest.SchemaVersion >= 3)
                        {
                            await HelperSecurity.VerifyInstalledRuntimeAsync(package, installDir, token);
                        }
                        else
                        {
                            await VerifyPackageSizeAsync(packagePath, package.Size);
                            await VerifySha256Async(packagePath, package.Sha256, token);
                            await HelperSecurity.VerifyInstalledRuntimeAsync(packagePath, installDir, package.Entry, token);
                        }
                        _entryPath = entryPath;
                        await report(PackageProgress("ready", "Diskiscanner가 최신 버전입니다.", manifest.ScannerVersion, package), token);
                        return;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        await report(new LauncherProgress
                        {
                            Stage = "repair",
                            Message = $"Diskiscanner 무결성 검사에 실패해 자동으로 복구합니다: {ex.Message}",
                            Version = manifest.ScannerVersion,
                            PackageId = package.Id,
                            PackageMode = package.Mode
                        }, token);
                    }
                }

                Directory.CreateDirectory(installDir);
                var packageReady = false;
                if (File.Exists(packagePath))
                {
                    try
                    {
                        await VerifyPackageSizeAsync(packagePath, package.Size);
                        await VerifySha256Async(packagePath, package.Sha256, token);
                        packageReady = true;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        SafeDelete(packagePath);
                        await report(new LauncherProgress
                        {
                            Stage = "download",
                            Message = $"로컬 설치 파일 검사에 실패해 다시 내려받습니다: {ex.Message}",
                            Version = manifest.ScannerVersion,
                            PackageId = package.Id,
                            PackageMode = package.Mode,
                            TotalBytes = package.Size
                        }, token);
                    }
                }

                if (!packageReady)
                {
                    HelperPlatform.EnsureDiskSpace(package, packageRoot);
                    await report(new LauncherProgress
                    {
                        Stage = "download",
                        Message = "OCR Diskiscanner를 내려받는 중입니다...",
                        Version = manifest.ScannerVersion,
                        PackageId = package.Id,
                        PackageMode = package.Mode,
                        TotalBytes = package.Size
                    }, token);
                    await DownloadAndVerifyPackageAsync(manifestUrl, manifest.ScannerVersion, package, packagePath, report, token);
                }

                await report(PackageProgress("checksum", "Diskiscanner 파일을 검사하는 중입니다...", manifest.ScannerVersion, package), token);
                await VerifyPackageSizeAsync(packagePath, package.Size);
                await VerifySha256Async(packagePath, package.Sha256, token);

                var tempDir = HelperSecurity.ResolvePathWithinRoot(runtimeRoot, installRelative + ".tmp");
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }

                Directory.CreateDirectory(tempDir);
                await report(PackageProgress("extract", "Diskiscanner를 설치하는 중입니다...", manifest.ScannerVersion, package), token);
                try
                {
                    ExtractZipSafe(packagePath, tempDir);
                    if (manifest.SchemaVersion >= 3)
                    {
                        await HelperSecurity.VerifyInstalledRuntimeAsync(package, tempDir, token);
                    }
                    else
                    {
                        await HelperSecurity.VerifyInstalledRuntimeAsync(packagePath, tempDir, package.Entry, token);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not HelperFailureException)
                {
                    throw new HelperFailureException(
                        ex is InvalidDataException ? "package_corrupt" : "install_failed",
                        "install",
                        ex is InvalidDataException ? "Diskiscanner 설치 파일이 손상되었습니다" : "Diskiscanner 설치 실패",
                        ex.Message,
                        "‘다시 내려받아 복구’를 선택하세요. Helper가 임시 파일을 지우고 다시 설치합니다.",
                        retryable: true,
                        new Dictionary<string, string> { ["packageId"] = package.Id },
                        ex);
                }
                if (Directory.Exists(installDir))
                {
                    Directory.Delete(installDir, recursive: true);
                }

                Directory.Move(tempDir, installDir);
                if (manifest.SchemaVersion >= 3)
                {
                    SafeDelete(packagePath);
                }
                _entryPath = entryPath;
                await report(PackageProgress("ready", "Diskiscanner 준비 완료.", manifest.ScannerVersion, package), token);
            }
            finally
            {
                _ensureGate.Release();
            }
        }

        public string CurrentEntryPath()
        {
            if (string.IsNullOrWhiteSpace(_entryPath) || !File.Exists(_entryPath))
            {
                throw new InvalidOperationException("Scanner runtime is not installed.");
            }

            return _entryPath;
        }

        public bool ShouldFallbackToSelfContained()
        {
            return _manifest?.SchemaVersion == 2
                && _selectedPackage?.Mode.Equals(ScannerPackageModes.FrameworkDependent, StringComparison.OrdinalIgnoreCase) == true
                && _selectedPackage.Framework is not null
                && !HelperPlatform.HasRequiredFramework(_selectedPackage.Framework);
        }

        private Uri ResolveManifestUrl()
        {
            if (_manifestUrlOverride is not null)
            {
                var overrideUri = _manifestUrlOverride();
                HelperSecurity.EnsureTrustedDownloadUri(overrideUri, "manifest");
                return overrideUri;
            }

            var baseUrl = Environment.GetEnvironmentVariable("DISKISCANNER_DOWNLOAD_BASE");
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                baseUrl = ResolveDownloadBaseFromLaunchOrigin();
            }

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                baseUrl = "http://localhost:8787";
            }

            var manifestUri = new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), ManifestPath.TrimStart('/'));
            HelperSecurity.EnsureTrustedDownloadUri(manifestUri, "manifest");
            return manifestUri;
        }

        private static LauncherProgress PackageProgress(string stage, string message, string version, ScannerPackage package)
        {
            return new LauncherProgress
            {
                Stage = stage,
                Message = message,
                Version = version,
                PackageId = package.Id,
                PackageMode = package.Mode,
                TotalBytes = package.Size
            };
        }

        private string? ResolveDownloadBaseFromLaunchOrigin()
        {
            if (!IsAllowedOrigin(_launchOrigin))
            {
                return null;
            }

            return _launchOrigin;
        }

        private async Task<ScannerManifest?> DownloadManifestAsync(Uri url, CancellationToken token)
        {
            using var response = await HelperSecurity.SendWithTrustedRedirectsAsync(
                _http,
                url,
                uri => new HttpRequestMessage(HttpMethod.Get, uri),
                HttpCompletionOption.ResponseHeadersRead,
                "manifest",
                token);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            return await JsonSerializer.DeserializeAsync(stream, HelperJsonContext.Default.ScannerManifest, token);
        }

        private async Task DownloadFileAsync(
            Uri url,
            string destination,
            string version,
            ScannerPackage package,
            Func<LauncherProgress, CancellationToken, Task> report,
            CancellationToken token)
        {
            var expectedSize = package.Size;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var temp = destination + ".download";

            var stopwatch = Stopwatch.StartNew();
            Exception? lastError = null;
            for (var attempt = 1; attempt <= PackageDownloadMaxAttempts; attempt++)
            {
                var existingBytes = File.Exists(temp) ? new FileInfo(temp).Length : 0L;
                if (expectedSize > 0 && existingBytes == expectedSize)
                {
                    await report(DownloadProgress(version, package, url, existingBytes, expectedSize, stopwatch, attempt, "OCR Diskiscanner 다운로드 완료."), token);
                    MoveCompletedPackage(temp, destination);
                    return;
                }

                if (expectedSize > 0 && existingBytes > expectedSize)
                {
                    SafeDelete(temp);
                    existingBytes = 0;
                }

                try
                {
                    var rangeOffset = existingBytes;
                    using var response = await HelperSecurity.SendWithTrustedRedirectsAsync(
                        _http,
                        url,
                        uri =>
                        {
                            var request = new HttpRequestMessage(HttpMethod.Get, uri);
                            if (rangeOffset > 0)
                            {
                                request.Headers.Range = new RangeHeaderValue(rangeOffset, null);
                            }

                            return request;
                        },
                        HttpCompletionOption.ResponseHeadersRead,
                        "package",
                        token);
                    if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable
                        && expectedSize > 0
                        && existingBytes == expectedSize)
                    {
                        await report(DownloadProgress(version, package, url, existingBytes, expectedSize, stopwatch, attempt, "OCR Diskiscanner 다운로드 완료."), token);
                        MoveCompletedPackage(temp, destination);
                        return;
                    }

                    if (existingBytes > 0 && response.StatusCode == HttpStatusCode.OK)
                    {
                        SafeDelete(temp);
                        existingBytes = 0;
                    }

                    response.EnsureSuccessStatusCode();
                    var responseLength = response.Content.Headers.ContentLength ?? 0;
                    var totalBytes = expectedSize > 0 ? expectedSize : existingBytes + responseLength;
                    await report(DownloadProgress(version, package, url, existingBytes, totalBytes, stopwatch, attempt, "OCR Diskiscanner를 내려받는 중입니다..."), token);

                    var downloaded = existingBytes;
                    await using (var input = await response.Content.ReadAsStreamAsync(token))
                    await using (var output = new FileStream(
                        temp,
                        existingBytes > 0 ? FileMode.Append : FileMode.Create,
                        FileAccess.Write,
                        FileShare.None,
                        bufferSize: 128 * 1024,
                        useAsync: true))
                    {
                        var buffer = new byte[128 * 1024];
                        var lastReport = Stopwatch.StartNew();
                        while (true)
                        {
                            var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
                            if (read <= 0)
                            {
                                break;
                            }

                            await output.WriteAsync(buffer.AsMemory(0, read), token);
                            downloaded += read;
                            if (lastReport.ElapsedMilliseconds >= DownloadProgressIntervalMs
                                || (totalBytes > 0 && downloaded >= totalBytes))
                            {
                                await report(DownloadProgress(version, package, url, downloaded, totalBytes, stopwatch, attempt, "OCR Diskiscanner를 내려받는 중입니다..."), token);
                                lastReport.Restart();
                            }
                        }

                        await output.FlushAsync(token);
                    }

                    await report(DownloadProgress(version, package, url, downloaded, totalBytes, stopwatch, attempt, "OCR Diskiscanner 다운로드 완료."), token);
                    MoveCompletedPackage(temp, destination);
                    return;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    lastError = ex;
                    var downloaded = File.Exists(temp) ? new FileInfo(temp).Length : 0L;
                    if (expectedSize > 0 && downloaded == expectedSize)
                    {
                        await report(DownloadProgress(version, package, url, downloaded, expectedSize, stopwatch, attempt, "OCR Diskiscanner 다운로드 완료."), token);
                        MoveCompletedPackage(temp, destination);
                        return;
                    }

                    if (attempt >= PackageDownloadMaxAttempts)
                    {
                        break;
                    }

                    await report(DownloadProgress(
                        version,
                        package,
                        url,
                        downloaded,
                        expectedSize,
                        stopwatch,
                        attempt + 1,
                        $"다운로드 연결이 끊겨 {attempt + 1}/{PackageDownloadMaxAttempts}번째로 다시 시도합니다..."), token);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(8, attempt * 2)), token);
                }
            }

            SafeDelete(temp);
            throw new IOException($"Scanner package download failed after {PackageDownloadMaxAttempts} attempts: {lastError?.Message}", lastError);
        }

        private static void MoveCompletedPackage(string temp, string destination)
        {
            if (File.Exists(destination))
            {
                File.Delete(destination);
            }

            File.Move(temp, destination);
        }

        private static LauncherProgress DownloadProgress(
            string version,
            ScannerPackage package,
            Uri url,
            long downloaded,
            long total,
            Stopwatch stopwatch,
            int attempt,
            string message)
        {
            var seconds = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
            double? percent = total > 0 ? Math.Clamp(downloaded * 100d / total, 0d, 100d) : null;
            return new LauncherProgress
            {
                Stage = "download",
                Message = message,
                Version = version,
                PackageId = package.Id,
                PackageMode = package.Mode,
                Url = url.ToString(),
                BytesDownloaded = Math.Max(0, downloaded),
                TotalBytes = total > 0 ? total : null,
                Percent = percent,
                BytesPerSecond = Math.Max(0, downloaded / seconds),
                Attempt = attempt,
                MaxAttempts = PackageDownloadMaxAttempts
            };
        }

        private async Task DownloadAndVerifyPackageAsync(
            Uri manifestUrl,
            string scannerVersion,
            ScannerPackage package,
            string packagePath,
            Func<LauncherProgress, CancellationToken, Task> report,
            CancellationToken token)
        {
            var urls = ResolvePackageUrls(manifestUrl, package).ToList();
            if (urls.Count == 0)
            {
                throw new InvalidOperationException("Scanner package URL is missing.");
            }

            var errors = new List<string>();
            foreach (var packageUrl in urls)
            {
                try
                {
                    await DownloadFileAsync(packageUrl, packagePath, scannerVersion, package, report, token);
                    await VerifyPackageSizeAsync(packagePath, package.Size);
                    await VerifySha256Async(packagePath, package.Sha256, token);
                    return;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errors.Add($"{packageUrl}: {ex.Message}");
                    SafeDelete(packagePath);
                    SafeDelete(packagePath + ".download");
                }
            }

            throw new HelperFailureException(
                "download_failed",
                "download",
                "Diskiscanner 다운로드 실패",
                $"모든 다운로드 주소에 실패했습니다: {string.Join(" | ", errors)}",
                "네트워크를 확인한 뒤 다시 시도하세요. Helper가 모든 대체 주소를 다시 시도합니다.",
                retryable: true,
                new Dictionary<string, string> { ["packageId"] = package.Id });
        }

        private static IEnumerable<Uri> ResolvePackageUrls(Uri manifestUrl, ScannerPackage package)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawUrl in package.PackageUrls)
            {
                if (string.IsNullOrWhiteSpace(rawUrl))
                {
                    continue;
                }

                var url = new Uri(manifestUrl, rawUrl.Trim());
                HelperSecurity.EnsureTrustedDownloadUri(url, "package");
                if (seen.Add(url.AbsoluteUri))
                {
                    yield return url;
                }
            }

        }

        private static Task VerifyPackageSizeAsync(string packagePath, long expectedSize)
        {
            if (expectedSize > 0)
            {
                var actualSize = new FileInfo(packagePath).Length;
                if (actualSize != expectedSize)
                {
                    throw new InvalidOperationException($"Scanner package size mismatch. Expected {expectedSize}, got {actualSize}.");
                }
            }

            return Task.CompletedTask;
        }

        private static void SafeDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static async Task VerifySha256Async(string path, string expectedHex, CancellationToken token)
        {
            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).ToLowerInvariant();
            if (!actual.Equals(expectedHex.Trim().ToLowerInvariant(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Scanner package checksum mismatch.");
            }
        }

        private static void ExtractZipSafe(string packagePath, string destination)
        {
            var rootFull = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using var archive = ZipFile.OpenRead(packagePath);
            foreach (var entry in archive.Entries)
            {
                var full = HelperSecurity.ResolvePathWithinRoot(rootFull, entry.FullName);

                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(full);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                entry.ExtractToFile(full, overwrite: true);
            }
        }

        private static string RuntimeRootDirectory()
        {
            var path = Path.Combine(HelperStorageManager.DefaultDataRoot(), "runtime");
            Directory.CreateDirectory(path);
            return path;
        }

        private static string PackageCacheDirectory()
        {
            var path = Path.Combine(HelperStorageManager.DefaultDataRoot(), "packages");
            Directory.CreateDirectory(path);
            return path;
        }

        private static string LocalDataRoot()
        {
            var root = HelperStorageManager.DefaultDataRoot();
            Directory.CreateDirectory(root);
            return root;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_listener.IsListening)
            {
                _listener.Stop();
            }

            _listener.Close();
            _capture.Dispose();
            _http.Dispose();
        }

        private sealed class OcrScanTestLease(HelperServer server) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    server.DecrementOcrScan();
                }
            }
        }
    }

    private sealed class BrowserSession : IAsyncDisposable
    {
        private readonly HelperServer _server;
        private readonly System.Net.WebSockets.WebSocket _browser;
        private readonly SemaphoreSlim _browserSendGate = new(1, 1);
        private ManagedScannerProcess? _scanner;
        private readonly ScanActivityGate _scanActivity = new();

        public BrowserSession(HelperServer server, System.Net.WebSockets.WebSocket browser)
        {
            _server = server;
            _browser = browser;
        }

        public async Task RunAsync(CancellationToken token)
        {
            await SendAsync("hello", new HelperHello
            {
                Service = ServiceName,
                Version = HelperVersion,
                ProtocolVersion = ProtocolVersion,
                Capabilities = [.. DefaultCapabilities],
                Scanner = _server.CurrentScannerState(),
                Capture = _server.CurrentCaptureState(),
                HelperUpdate = HelperInstallationManager.CurrentPendingUpdate(),
            }, token);

            while (_browser.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var json = await ReceiveTextAsync(_browser, token);
                if (json is null)
                {
                    break;
                }

                HelperEnvelope? envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize(json, HelperJsonContext.Default.HelperEnvelope);
                }
                catch
                {
                    continue;
                }

                if (envelope is null)
                {
                    continue;
                }

                try
                {
                    await HandleEnvelopeAsync(envelope, token);
                }
                catch (Exception ex)
                {
                    FinishOcrScan();
                    await SendAsync("scan_error", HelperErrors.FromException(ex, "prepare"), CancellationToken.None);
                }
            }
        }

        public async Task TrySendEventAsync(string cmd, object? data, CancellationToken token)
        {
            try
            {
                await SendAsync(cmd, data, token);
            }
            catch
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            FinishOcrScan();
            if (_scanner is not null)
            {
                await _scanner.DisposeAsync();
                _scanner = null;
            }

            try
            {
                if (_browser.State == WebSocketState.Open)
                {
                    await _browser.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
                }
            }
            catch
            {
            }

            _browser.Dispose();
            _browserSendGate.Dispose();
        }

        private async Task HandleEnvelopeAsync(HelperEnvelope envelope, CancellationToken token)
        {
            switch (envelope.Cmd)
            {
                case "ping":
                    await SendAsync("pong", new PongMessage { Time = DateTimeOffset.Now }, token);
                    break;

                case "ensure_scanner":
                    await EnsureScannerProcessAsync(token);
                    break;

                case "repair_scanner":
                    await EnsureScannerProcessAsync(token, forceRepair: true);
                    break;

                case "restart_scanner_elevated":
                    await EnsureScannerProcessAsync(token, elevated: true, forceRestart: true);
                    break;

                case "open_log_folder":
                    OpenLogFolder();
                    await SendAsync("launcher_progress", new LauncherProgress
                    {
                        Stage = "logs",
                        Message = "Helper 로그 폴더를 열었습니다."
                    }, token);
                    break;

                case "get_diagnostics":
                    await SendAsync("helper_diagnostics", new HelperDiagnosticsResponse
                    {
                        RequestId = RequestId(envelope.Data),
                        HelperVersion = HelperVersion,
                        ProtocolVersion = ProtocolVersion,
                        LogDirectory = HelperLog.DirectoryPath,
                        Capabilities = [.. DefaultCapabilities],
                        Scanner = _server.CurrentScannerState(),
                        Capture = _server.CurrentCaptureState(),
                        HelperUpdate = HelperInstallationManager.CurrentPendingUpdate(),
                    }, token);
                    break;

                case "confirm_helper_update":
                    var confirmRequestId = RequestId(envelope.Data);
                    try
                    {
                        var transactionId = StringProperty(envelope.Data, "transactionId");
                        var commit = HelperInstallationManager.ConfirmPendingUpdate(transactionId);
                        await SendAsync("helper_update_commit_result", new HelperUpdateCommitResponse
                        {
                            RequestId = confirmRequestId,
                            TransactionId = commit.TransactionId,
                            Committed = commit.Committed,
                            PreviousVersion = commit.PreviousVersion,
                        }, token);
                    }
                    catch (Exception ex)
                    {
                        var error = HelperErrors.FromException(ex, "helper_update");
                        error.Code = "helper_update_confirmation_failed";
                        error.Phase = "helper";
                        error.Title = "스캔 도우미 업데이트 확인 실패";
                        error.Remedy = "구버전 Helper가 자동으로 복구됩니다. 웹 페이지가 다시 연결될 때까지 기다린 뒤 다시 시도하세요.";
                        error.Retryable = true;
                        error.Details["requestId"] = confirmRequestId;
                        await SendAsync("helper_update_error", error, CancellationToken.None);
                    }
                    break;

                case "get_storage_info":
                    await SendAsync("storage_info", new StorageInfoResponse
                    {
                        RequestId = RequestId(envelope.Data),
                        Storage = _server.CurrentStorageInfo()
                    }, token);
                    break;

                case "cleanup_storage":
                    var cleanup = _server.CleanupStorage();
                    await SendAsync("storage_cleanup_result", new StorageCleanupResponse
                    {
                        RequestId = RequestId(envelope.Data),
                        Result = cleanup
                    }, token);
                    break;

                case "update_helper":
                    var updateRequestId = RequestId(envelope.Data);
                    try
                    {
                        var preparation = await HelperUpdateManager.PrepareAsync(
                            _server.ResolveHelperManifestUrl(),
                            HelperVersion,
                            async (progress, ct) =>
                            {
                                progress.RequestId = updateRequestId;
                                await SendAsync("helper_update_progress", progress, ct);
                            },
                            token);
                        await SendAsync("helper_update_result", new HelperUpdateResponse
                        {
                            RequestId = updateRequestId,
                            UpdateAvailable = preparation.UpdateAvailable,
                            CurrentVersion = preparation.CurrentVersion,
                            AvailableVersion = preparation.AvailableVersion,
                            Restarting = preparation.UpdateAvailable
                        }, token);
                        if (preparation.UpdateAvailable)
                        {
                            await _server.ShutdownCaptureAsync();
                            HelperInstallationManager.LaunchPreparedUpdate(preparation.ExecutablePath);
                            await Task.Delay(250, CancellationToken.None);
                            Environment.Exit(0);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        var source = HelperErrors.FromException(ex, "helper_update");
                        var sourceCode = source.Code;
                        source.Code = "helper_update_failed";
                        source.Phase = "helper";
                        source.Title = "스캔 도우미 업데이트 실패";
                        source.Remedy = "네트워크를 확인한 뒤 다시 시도하세요. 계속 실패하면 최신 Helper를 직접 내려받으세요.";
                        source.Retryable = true;
                        source.Actions =
                        [
                            new HelperErrorAction { Kind = "update_helper", Label = "자동 업데이트 다시 시도" },
                            new HelperErrorAction { Kind = "download_helper", Label = "직접 내려받기" },
                            new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" }
                        ];
                        source.Details["requestId"] = updateRequestId;
                        source.Details["sourceCode"] = sourceCode;
                        await SendAsync("helper_update_error", source, CancellationToken.None);
                    }
                    break;

                case "scan_req":
                    if (_server.IsCaptureActive)
                    {
                        await SendAsync("scan_error", CreateCaptureBusyScanError(), token);
                        break;
                    }
                    StartOcrScan();
                    await EnsureScannerProcessAsync(token);
                    if (_scanner is not null)
                    {
                        var delivered = await _scanner.TrySendRawAsync(
                            JsonSerializer.Serialize(envelope, HelperJsonContext.Default.HelperEnvelope),
                            token);
                        if (!delivered)
                        {
                            await ScannerExitedAsync(_scanner.ExitCodeOrUnknown, CancellationToken.None);
                        }
                    }
                    break;

                case "start_scan":
                    if (_server.IsCaptureActive)
                    {
                        await SendAsync("scan_error", CreateCaptureBusyScanError(), token);
                    }
                    break;

                case "scan_stop":
                    if (_scanner is not null)
                    {
                        var delivered = await _scanner.TrySendRawAsync(
                            JsonSerializer.Serialize(envelope, HelperJsonContext.Default.HelperEnvelope),
                            token);
                        if (!delivered)
                        {
                            await ScannerExitedAsync(_scanner.ExitCodeOrUnknown, CancellationToken.None);
                        }
                    }
                    else
                    {
                        await ScannerExitedAsync(-1, CancellationToken.None);
                    }
                    break;

                case "ensure_capture":
                {
                    var captureRequestId = RequestId(envelope.Data);
                    try
                    {
                        var forceRepair = BoolProperty(envelope.Data, "forceRepair");
                        var result = await _server.Capture.EnsureCaptureAsync(
                            captureRequestId,
                            forceRepair,
                            (progress, ct) => SendAsync("capture_ensure_progress", progress, ct),
                            token);
                        await SendAsync("capture_ready", result, token);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        await SendAsync(
                            "capture_error",
                            CaptureErrors.FromException(ex, "prepare", captureRequestId),
                            CancellationToken.None);
                    }
                    break;
                }

                case "start_capture":
                {
                    var captureRequestId = RequestId(envelope.Data);
                    try
                    {
                        var mode = NullableStringProperty(envelope.Data, "mode");
                        var region = NullableStringProperty(envelope.Data, "region");
                        await _server.Capture.StartCaptureAsync(
                            captureRequestId,
                            mode,
                            region,
                            () => _server.IsOcrScanActive,
                            token,
                            onStarted: (started, ct) => SendAsync("capture_started", started, ct));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        await SendAsync(
                            "capture_error",
                            CaptureErrors.FromException(ex, "launch", captureRequestId),
                            CancellationToken.None);
                    }
                    break;
                }

                case "stop_capture":
                {
                    var captureRequestId = RequestId(envelope.Data);
                    try
                    {
                        var taskId = NullableStringProperty(envelope.Data, "taskId");
                        var stopped = await _server.Capture.StopCaptureAsync(
                            captureRequestId,
                            taskId,
                            "user_requested",
                            token);
                        await SendAsync("capture_stopped", stopped, token);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        await SendAsync(
                            "capture_error",
                            CaptureErrors.FromException(ex, "stop", captureRequestId),
                            CancellationToken.None);
                    }
                    break;
                }

                case "get_capture_status":
                {
                    var captureRequestId = RequestId(envelope.Data);
                    try
                    {
                        var statusResult = _server.Capture.GetStatusResult(captureRequestId);
                        await SendAsync("capture_status_result", statusResult, token);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        await SendAsync(
                            "capture_error",
                            CaptureErrors.FromException(ex, "status", captureRequestId),
                            CancellationToken.None);
                    }
                    break;
                }
            }
        }

        private async Task EnsureScannerProcessAsync(
            CancellationToken token,
            bool forceRepair = false,
            bool elevated = false,
            bool forceRestart = false)
        {
            if (!forceRestart && !forceRepair && _scanner is { IsConnected: true })
            {
                await SendAsync("scanner_ready", _server.CurrentScannerState(), token);
                return;
            }

            if (_scanner is not null)
            {
                await _scanner.DisposeAsync();
                _scanner = null;
            }

            await SendAsync("launcher_progress", new LauncherProgress { Stage = "queue", Message = "Diskiscanner 작업을 준비하는 중입니다..." }, token);
            await _server.EnsureScannerAsync(
                (progress, ct) => SendAsync("launcher_progress", progress, ct),
                token,
                forceRepair);

            var childToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            try
            {
                _scanner = await ManagedScannerProcess.StartAsync(
                    _server.CurrentEntryPath(),
                    childToken,
                    elevated,
                    ForwardScannerMessageAsync,
                    ScannerExitedAsync,
                    ScannerTransportFailedAsync,
                    token);
            }
            catch (HelperFailureException) when (_server.ShouldFallbackToSelfContained())
            {
                await SendAsync("launcher_progress", new LauncherProgress
                {
                    Stage = "fallback",
                    Message = ".NET 8을 시작 전에 사용할 수 없어 호환 패키지로 자동 전환합니다.",
                    SelectionReason = "desktop-runtime-disappeared"
                }, token);
                await _server.EnsureScannerAsync(
                    (progress, ct) => SendAsync("launcher_progress", progress, ct),
                    token,
                    forceRepair: false,
                    forceSelfContained: true);
                childToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
                _scanner = await ManagedScannerProcess.StartAsync(
                    _server.CurrentEntryPath(),
                    childToken,
                    elevated,
                    ForwardScannerMessageAsync,
                    ScannerExitedAsync,
                    ScannerTransportFailedAsync,
                    token);
            }
            _server.MarkScannerActive();
            await SendAsync("scanner_ready", _server.CurrentScannerState(), token);
            if (HelperInstallationManager.ConsumePostUpdateStoragePreservation())
            {
                HelperLog.Write("AUTOMATIC_CLEANUP_SKIPPED reason=helper-update-preservation");
            }
            else
            {
                try
                {
                    _server.CleanupStorage();
                }
                catch (Exception ex)
                {
                    HelperLog.Write($"AUTOMATIC_CLEANUP_FAILED error={ex.Message}");
                }
            }
        }

        private static string RequestId(JsonElement data)
        {
            return data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("requestId", out var requestId)
                ? requestId.GetString() ?? ""
                : "";
        }

        private static string StringProperty(JsonElement data, string name)
        {
            return data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? ""
                : "";
        }

        private static string? NullableStringProperty(JsonElement data, string name)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out var value))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static bool BoolProperty(JsonElement data, string name)
        {
            return data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty(name, out var value)
                && value.ValueKind is JsonValueKind.True or JsonValueKind.False
                && value.GetBoolean();
        }

        private void StartOcrScan()
        {
            if (_scanActivity.TryStart())
            {
                _server.IncrementOcrScan();
            }
        }

        private bool FinishOcrScan()
        {
            if (_scanActivity.Finish())
            {
                _server.DecrementOcrScan();
                return true;
            }

            return false;
        }

        private static HelperErrorMessage CreateCaptureBusyScanError()
        {
            return new HelperErrorMessage
            {
                Code = "capture_busy",
                Phase = "scan",
                Title = "패킷 캡처 작업이 진행 중입니다",
                Message = "지금 패킷 캡처 작업이 실행 중이라 화면 스캔(OCR)을 함께 시작할 수 없습니다.",
                Remedy = "먼저 패킷 캡처 작업을 중지하거나 끝날 때까지 기다린 뒤 OCR 스캔을 시작하세요.",
                Retryable = true,
                Actions =
                [
                    new HelperErrorAction { Kind = "retry_scan", Label = "스캔 다시 시도" },
                    new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" },
                ],
            };
        }

        private static void OpenLogFolder()
        {
            Directory.CreateDirectory(HelperLog.DirectoryPath);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{HelperLog.DirectoryPath}\"",
                UseShellExecute = true
            });
        }

        private async Task ForwardScannerMessageAsync(string json, CancellationToken token)
        {
            if (_browser.State != WebSocketState.Open)
            {
                return;
            }

            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                var cmd = root.TryGetProperty("cmd", out var lowerCmd)
                    ? lowerCmd.GetString()
                    : root.TryGetProperty("Cmd", out var upperCmd) ? upperCmd.GetString() : null;
                if (cmd is "scan_complete" or "scan_error")
                {
                    FinishOcrScan();
                }
            }
            catch
            {
            }

            var bytes = Encoding.UTF8.GetBytes(json);
            await SendBrowserBytesAsync(bytes, token);
        }

        private async Task ScannerExitedAsync(int exitCode, CancellationToken token)
        {
            if (!FinishOcrScan() || _browser.State != WebSocketState.Open)
            {
                return;
            }

            var unsignedCode = unchecked((uint)exitCode);
            var exception = new InvalidOperationException($"Scanner exited during an active scan with code 0x{unsignedCode:X8}.");
            var diagnosticId = HelperLog.RecordException("scanner_process_exited", "scan", exception);
            await SendAsync("scan_error", new HelperErrorMessage
            {
                Code = "scanner_process_exited",
                Phase = "scan",
                Title = "Diskiscanner 프로세스가 예기치 않게 종료되었습니다",
                Message = $"스캔 중에 Diskiscanner 하위 프로세스가 종료되었습니다(종료 코드 0x{unsignedCode:X8}).",
                Remedy = "다시 연결해 스캔하세요. 계속되면 로그를 열고 종료 코드를 알려 주세요.",
                Retryable = true,
                Actions =
                {
                    new HelperErrorAction { Kind = "retry_connect", Label = "다시 연결" },
                    new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" }
                },
                DiagnosticId = diagnosticId,
                Details = new Dictionary<string, string> { ["exitCode"] = $"0x{unsignedCode:X8}" }
            }, token);
        }

        private async Task ScannerTransportFailedAsync(Exception exception, CancellationToken token)
        {
            if (!FinishOcrScan() || _browser.State != WebSocketState.Open)
            {
                return;
            }

            var messageTooLarge = exception is ScannerMessageTooLargeException;
            var code = messageTooLarge ? "scanner_message_too_large" : "scanner_transport_failed";
            var diagnosticId = HelperLog.RecordException(code, "scan", exception);
            await SendAsync("scan_error", new HelperErrorMessage
            {
                Code = code,
                Phase = "scan",
                Title = messageTooLarge ? "스캔 결과 메시지가 너무 큽니다" : "Diskiscanner 결과 전송 실패",
                Message = messageTooLarge
                    ? $"Diskiscanner가 반환한 메시지 하나가 안전 한도 {MaxWebSocketMessageBytes / 1024 / 1024} MiB를 넘었습니다."
                    : "Helper가 Diskiscanner 결과를 읽거나 전달할 때 예외가 발생했습니다.",
                Remedy = "인식한 결과는 웹 페이지에 안전하게 남습니다. Diskiscanner를 업데이트한 뒤 다시 시도하고, 계속되면 로그를 여세요.",
                Retryable = true,
                Actions =
                {
                    new HelperErrorAction { Kind = "retry_scan", Label = "다시 스캔" },
                    new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" }
                },
                DiagnosticId = diagnosticId
            }, token);
        }

        private async Task SendAsync(string cmd, object? data, CancellationToken token)
        {
            if (_browser.State != WebSocketState.Open)
            {
                return;
            }

            var json = JsonSerializer.Serialize(new HelperEnvelope(cmd, data), HelperJsonContext.Default.HelperEnvelope);
            var bytes = Encoding.UTF8.GetBytes(json);
            await SendBrowserBytesAsync(bytes, token);
        }

        private async Task SendBrowserBytesAsync(byte[] bytes, CancellationToken token)
        {
            await _browserSendGate.WaitAsync(token);
            try
            {
                if (_browser.State == WebSocketState.Open)
                {
                    await _browser.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
                }
            }
            finally
            {
                _browserSendGate.Release();
            }
        }
    }

    internal sealed class ScanActivityGate
    {
        private int _active;

        public bool IsActive => Volatile.Read(ref _active) != 0;

        public void Start()
        {
            Volatile.Write(ref _active, 1);
        }

        public bool TryStart()
        {
            return Interlocked.Exchange(ref _active, 1) == 0;
        }

        public bool Finish()
        {
            return Interlocked.Exchange(ref _active, 0) != 0;
        }
    }

    internal static async Task RunScannerSupervisorAsync(
        Func<CancellationToken, Task> pumpMessages,
        Func<CancellationToken, Task<int>> waitForExit,
        Func<CancellationToken, Task<int>> terminateAndWait,
        Func<bool> expectedShutdown,
        Action stopMessagePump,
        Func<int, CancellationToken, Task> onExited,
        Func<Exception, CancellationToken, Task> onPumpFailed,
        Action<Exception> onPumpFault,
        CancellationToken token)
    {
        using var supervisorCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pumpTask = pumpMessages(supervisorCts.Token);
        var exitTask = waitForExit(supervisorCts.Token);
        var completed = await Task.WhenAny(pumpTask, exitTask);

        if (token.IsCancellationRequested || expectedShutdown())
        {
            supervisorCts.Cancel();
            stopMessagePump();
            await ObserveAsync(pumpTask, null);
            await ObserveAsync(exitTask, null);
            return;
        }

        int exitCode;
        Exception? pumpException = null;
        if (completed == exitTask)
        {
            try
            {
                exitCode = await exitTask;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || expectedShutdown())
            {
                return;
            }
            catch (Exception ex)
            {
                onPumpFault(ex);
                exitCode = await TerminateSafelyAsync(terminateAndWait, onPumpFault);
            }

            supervisorCts.Cancel();
            stopMessagePump();
            if (!token.IsCancellationRequested && !expectedShutdown())
            {
                await onExited(exitCode, CancellationToken.None);
            }

            await ObserveAsync(pumpTask, onPumpFault);
            return;
        }
        else
        {
            try
            {
                await pumpTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                pumpException = ex;
                onPumpFault(ex);
            }
            if (token.IsCancellationRequested || expectedShutdown())
            {
                supervisorCts.Cancel();
                await ObserveAsync(exitTask, null);
                return;
            }

            supervisorCts.Cancel();
            stopMessagePump();
            await ObserveAsync(exitTask, null);
            exitCode = await TerminateSafelyAsync(terminateAndWait, onPumpFault);
        }

        if (!token.IsCancellationRequested && !expectedShutdown())
        {
            if (pumpException is not null)
            {
                await onPumpFailed(pumpException, CancellationToken.None);
            }
            else
            {
                await onExited(exitCode, CancellationToken.None);
            }
        }

        static async Task<int> TerminateSafelyAsync(
            Func<CancellationToken, Task<int>> terminate,
            Action<Exception> report)
        {
            try
            {
                return await terminate(CancellationToken.None);
            }
            catch (Exception ex)
            {
                report(ex);
                return -1;
            }
        }

        static async Task ObserveAsync(Task task, Action<Exception>? report)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                report?.Invoke(ex);
            }
        }
    }

    internal sealed class ManagedScannerProcess : IAsyncDisposable
    {
        private readonly ClientWebSocket _scannerWs;
        private readonly Process _process;
        private readonly CancellationTokenSource _lifetimeCts;
        private Task _supervisorTask = Task.CompletedTask;
        private int _expectedShutdown;
        private int _disposed;

        private ManagedScannerProcess(ClientWebSocket scannerWs, Process process, CancellationToken token)
        {
            _scannerWs = scannerWs;
            _process = process;
            _lifetimeCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        }

        public bool IsConnected => _scannerWs.State == WebSocketState.Open && !_process.HasExited;

        public int ExitCodeOrUnknown
        {
            get
            {
                try
                {
                    return _process.HasExited ? _process.ExitCode : -1;
                }
                catch
                {
                    return -1;
                }
            }
        }

        public static async Task<ManagedScannerProcess> StartAsync(
            string entryPath,
            string childToken,
            bool elevated,
            Func<string, CancellationToken, Task> forward,
            Func<int, CancellationToken, Task> onExited,
            Func<Exception, CancellationToken, Task> onPumpFailed,
            CancellationToken token)
        {
            var port = ReserveTcpPort();
            Process process;
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = entryPath,
                    Arguments = $"--ws-child {port} --child-token {childToken} --no-browser --output-root \"{Path.Combine(HelperStorageManager.DefaultDataRoot(), "outputs")}\"",
                    WorkingDirectory = Path.GetDirectoryName(entryPath),
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                if (elevated)
                {
                    startInfo.Verb = "runas";
                }

                process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Cannot start scanner process.");
                HelperLog.Write($"SCANNER_PROCESS_STARTED pid={process.Id} entry={entryPath} shell={startInfo.UseShellExecute} elevated={elevated}");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new HelperFailureException(
                    "uac_cancelled",
                    "launch",
                    "관리자 권한 승인을 취소했습니다",
                    "Windows 관리자 권한 확인을 취소해 Diskiscanner가 시작되지 않았습니다.",
                    "게임이 관리자 권한으로 실행 중이면 관리자 권한으로 다시 시작하고 UAC를 확인하세요.",
                    retryable: true,
                    innerException: ex);
            }
            catch (Exception ex) when (ex is not HelperFailureException)
            {
                throw new HelperFailureException(
                    "child_start_failed",
                    "launch",
                    "OCR Diskiscanner를 시작할 수 없습니다",
                    ex.Message,
                    "‘다시 내려받아 복구’를 선택하세요. 문제가 계속되면 로그를 여세요.",
                    retryable: true,
                    innerException: ex);
            }

            ClientWebSocket? ws = null;
            try
            {
                var uri = new Uri($"ws://127.0.0.1:{port}/ws/{childToken}");
                // Cold-starting the self-contained OCR scanner + ONNX runtime on a clean
                // Windows 11 machine (especially during first-run Defender scanning) can
                // exceed 20s; use a wall-clock 45s budget while still exiting immediately
                // once connected or if the child exits.
                ws = await ConnectScannerSocketWithRetryAsync(
                    uri,
                    () => process.HasExited,
                    () => process.ExitCode,
                    TimeSpan.FromSeconds(45),
                    token);

                var managed = new ManagedScannerProcess(ws, process, token);
                managed.StartSupervisor(forward, onExited, onPumpFailed);
                return managed;
            }
            catch
            {
                ws?.Dispose();
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                }

                process.Dispose();
                throw;
            }
        }

        internal static async Task<ClientWebSocket> ConnectScannerSocketWithRetryAsync(
            Uri uri,
            Func<bool> hasExited,
            Func<int> getExitCode,
            TimeSpan handshakeTimeout,
            CancellationToken token,
            TimeSpan? retryDelay = null)
        {
            var effectiveRetryDelay = retryDelay ?? TimeSpan.FromMilliseconds(250);
            Exception? last = null;
            var handshakeWatch = Stopwatch.StartNew();
            while (handshakeWatch.Elapsed < handshakeTimeout)
            {
                token.ThrowIfCancellationRequested();
                if (hasExited())
                {
                    throw ChildExited(getExitCode());
                }

                var remainingBeforeAttempt = handshakeTimeout - handshakeWatch.Elapsed;
                if (remainingBeforeAttempt <= TimeSpan.Zero)
                {
                    break;
                }

                var attemptWs = new ClientWebSocket();
                try
                {
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    attemptCts.CancelAfter(remainingBeforeAttempt);
                    await attemptWs.ConnectAsync(uri, attemptCts.Token);
                    if (attemptWs.State == WebSocketState.Open)
                    {
                        return attemptWs;
                    }

                    attemptWs.Dispose();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    attemptWs.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    attemptWs.Dispose();
                    last = ex;
                    if (hasExited())
                    {
                        throw ChildExited(getExitCode());
                    }

                    var remaining = handshakeTimeout - handshakeWatch.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                    {
                        break;
                    }

                    await Task.Delay(remaining < effectiveRetryDelay ? remaining : effectiveRetryDelay, token);
                }
            }

            var timeoutSeconds = Math.Max(1, (int)Math.Round(handshakeTimeout.TotalSeconds));
            throw new HelperFailureException(
                "child_handshake_timeout",
                "launch",
                "Diskiscanner 시작 시간 초과",
                $"Diskiscanner 프로세스는 시작됐지만 {timeoutSeconds}초 안에 로컬 연결을 마치지 못했습니다: {last?.Message}",
                "다시 시도하세요. 문제가 계속되면 로그를 열어 시작 단계 오류를 확인하세요.",
                retryable: true);
        }

        public async Task<bool> TrySendRawAsync(string json, CancellationToken token)
        {
            if (!IsConnected)
            {
                return false;
            }

            try
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                await _scannerWs.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
                return true;
            }
            catch (Exception ex) when (
                ex is WebSocketException or InvalidOperationException or ObjectDisposedException
                || ex is OperationCanceledException && !token.IsCancellationRequested)
            {
                try { _scannerWs.Abort(); } catch { }
                return false;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            Volatile.Write(ref _expectedShutdown, 1);
            _lifetimeCts.Cancel();
            try { _scannerWs.Abort(); } catch { }
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }

            try { await _supervisorTask; } catch { }
            _scannerWs.Dispose();
            _process.Dispose();
            _lifetimeCts.Dispose();
        }

        private void StartSupervisor(
            Func<string, CancellationToken, Task> forward,
            Func<int, CancellationToken, Task> onExited,
            Func<Exception, CancellationToken, Task> onPumpFailed)
        {
            _supervisorTask = RunScannerSupervisorAsync(
                PumpMessagesAsync,
                cancellation => WaitForExitCodeAsync(_process, cancellation),
                cancellation => TerminateAndWaitAsync(_process, cancellation),
                () => Volatile.Read(ref _expectedShutdown) != 0,
                () =>
                {
                    try { _scannerWs.Abort(); } catch { }
                },
                onExited,
                onPumpFailed,
                ex => HelperLog.RecordException("scanner_process_pump", "scan", ex),
                _lifetimeCts.Token);

            async Task PumpMessagesAsync(CancellationToken cancellation)
            {
                while (_scannerWs.State == WebSocketState.Open && !cancellation.IsCancellationRequested)
                {
                    var message = await ReceiveTextAsync(_scannerWs, cancellation);
                    if (message is null)
                    {
                        break;
                    }

                    await forward(message, cancellation);
                }
            }
        }

        private static async Task<int> WaitForExitCodeAsync(Process process, CancellationToken token)
        {
            var processId = process.Id;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!IsProcessAlive(processId))
                {
                    return -1;
                }

                await Task.Delay(100, token);
            }
        }

        private static bool IsProcessAlive(int processId)
        {
            try
            {
                using var probe = Process.GetProcessById(processId);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static async Task<int> TerminateAndWaitAsync(Process process, CancellationToken token)
        {
            if (!process.HasExited)
            {
                try
                {
                    using var graceCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    graceCts.CancelAfter(TimeSpan.FromSeconds(2));
                    await process.WaitForExitAsync(graceCts.Token);
                }
                catch (OperationCanceledException)
                {
                }
            }

            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }

            return process.ExitCode;
        }

        private static HelperFailureException ChildExited(int exitCode)
        {
            var unsignedCode = unchecked((uint)exitCode);
            if (unsignedCode == 0xC0000135)
            {
                return new HelperFailureException(
                    "native_dependency_missing",
                    "launch",
                    "Diskiscanner 실행 구성 요소가 없습니다",
                    $"Diskiscanner를 시작할 때 기본 DLL을 찾지 못했습니다(종료 코드 0x{unsignedCode:X8}).",
                    "‘다시 내려받아 복구’를 선택하세요. VC 실행 구성 요소는 패키지에 포함되어야 합니다.",
                    retryable: true,
                    new Dictionary<string, string> { ["exitCode"] = $"0x{unsignedCode:X8}" });
            }

            return new HelperFailureException(
                "child_exited",
                "launch",
                "Diskiscanner가 시작한 뒤 바로 종료되었습니다",
                $"Diskiscanner가 연결되기 전에 종료되었습니다. 종료 코드는 0x{unsignedCode:X8}입니다.",
                "‘다시 내려받아 복구’를 선택하세요. 문제가 계속되면 로그를 열고 진단 번호를 알려 주세요.",
                retryable: true,
                new Dictionary<string, string> { ["exitCode"] = $"0x{unsignedCode:X8}" });
        }

        private static int ReserveTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }

    internal static bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
        {
            return false;
        }

        return origin.Equals("http://localhost:8787", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("http://127.0.0.1:8787", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://zzzcaculator.top", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://zzzcaculator.top:8443", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://www.zzzcaculator.top", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://www.zzzcaculator.top:8443", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://zztisolation.github.io", StringComparison.OrdinalIgnoreCase)
            || origin.Equals("https://jahooyoung.github.io", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddCorsHeaders(HttpListenerResponse response, string? origin)
    {
        if (IsCorsReadableOrigin(origin))
        {
            response.Headers["Access-Control-Allow-Origin"] = origin;
        }

        response.Headers["Access-Control-Allow-Methods"] = "GET,POST,OPTIONS";
        response.Headers["Access-Control-Allow-Headers"] = "Content-Type";
        response.Headers["Access-Control-Allow-Private-Network"] = "true";
    }

    internal static bool IsCorsReadableOrigin(string? origin)
    {
        return Uri.TryCreate(origin, UriKind.Absolute, out var parsed)
            && parsed.Scheme is "http" or "https";
    }

    private static async Task SendJsonAsync(HttpListenerResponse response, int statusCode, object payload, CancellationToken token)
    {
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, ResolveJsonTypeInfo(payload.GetType())));
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, token);
        response.Close();
    }

    private static async Task SendTextAsync(HttpListenerResponse response, int statusCode, string text, CancellationToken token)
    {
        response.StatusCode = statusCode;
        response.ContentType = "text/plain; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(text);
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, token);
        response.Close();
    }

    private static async Task<string?> ReceiveTextAsync(System.Net.WebSockets.WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[64 * 1024];
        await using var stream = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (socket.State == WebSocketState.CloseReceived)
                {
                    await socket.CloseOutputAsync(
                        result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                        result.CloseStatusDescription,
                        CancellationToken.None);
                }

                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                throw new InvalidDataException("Helper WebSocket accepts text messages only.");
            }

            EnsureScannerMessageSize(stream.Length, result.Count);

            stream.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    internal static void EnsureScannerMessageSize(long currentLength, int incomingLength)
    {
        if (currentLength < 0 || incomingLength < 0 || currentLength + incomingLength > MaxWebSocketMessageBytes)
        {
            throw new ScannerMessageTooLargeException(MaxWebSocketMessageBytes);
        }
    }

    internal sealed class ScannerMessageTooLargeException(int maximumBytes)
        : IOException($"Helper WebSocket message exceeds {maximumBytes} bytes.");

    private sealed class HelperEnvelope
    {
        public string Cmd { get; set; } = "";
        public JsonElement Data { get; set; }

        public HelperEnvelope()
        {
        }

        public HelperEnvelope(string cmd, object? data)
        {
            Cmd = cmd;
            Data = data is null ? default : JsonSerializer.SerializeToElement(data, ResolveJsonTypeInfo(data.GetType()));
        }

    }

    private sealed class TokenRequest
    {
        public string Origin { get; set; } = "";
    }

    private sealed class TokenResponse
    {
        public string Token { get; set; } = "";
    }

    private sealed class HelperInfoResponse
    {
        public string Service { get; set; } = "";
        public string Version { get; set; } = "";
        public int ProtocolVersion { get; set; }
        public List<string> Capabilities { get; set; } = [];
        public ScannerState Scanner { get; set; } = new();
        public CaptureState Capture { get; set; } = new();
        public HelperUpdateTransactionInfo? HelperUpdate { get; set; }
    }

    private sealed class HelperHello
    {
        public string Service { get; set; } = "";
        public string Version { get; set; } = "";
        public int ProtocolVersion { get; set; }
        public List<string> Capabilities { get; set; } = [];
        public ScannerState Scanner { get; set; } = new();
        public CaptureState Capture { get; set; } = new();
        public HelperUpdateTransactionInfo? HelperUpdate { get; set; }
    }

    internal sealed class ScannerState
    {
        public string? Version { get; set; }
        public bool Installed { get; set; }
        public string? Entry { get; set; }
        public string? PackageId { get; set; }
        public string? PackageMode { get; set; }
        public bool? DesktopRuntimeAvailable { get; set; }
    }

    internal sealed class LauncherProgress
    {
        public string Stage { get; set; } = "";
        public string Message { get; set; } = "";
        public string? Version { get; set; }
        public string? Url { get; set; }
        public long? BytesDownloaded { get; set; }
        public long? TotalBytes { get; set; }
        public double? Percent { get; set; }
        public double? BytesPerSecond { get; set; }
        public int? Attempt { get; set; }
        public int? MaxAttempts { get; set; }
        public string? PackageId { get; set; }
        public string? PackageMode { get; set; }
        public string? SelectionReason { get; set; }
        public long? RequiredBytes { get; set; }
    }

    private sealed class HelperDiagnosticsResponse
    {
        public string RequestId { get; set; } = "";
        public string HelperVersion { get; set; } = "";
        public int ProtocolVersion { get; set; }
        public string LogDirectory { get; set; } = "";
        public List<string> Capabilities { get; set; } = [];
        public ScannerState Scanner { get; set; } = new();
        public CaptureState Capture { get; set; } = new();
        public HelperUpdateTransactionInfo? HelperUpdate { get; set; }
    }

    private sealed class HelperUpdateCommitResponse
    {
        public string RequestId { get; set; } = "";
        public string TransactionId { get; set; } = "";
        public bool Committed { get; set; }
        public string PreviousVersion { get; set; } = "";
    }

    private sealed class StorageInfoResponse
    {
        public string RequestId { get; set; } = "";
        public HelperStorageSnapshot Storage { get; set; } = new();
    }

    private sealed class StorageCleanupResponse
    {
        public string RequestId { get; set; } = "";
        public HelperStorageCleanupResult Result { get; set; } = new();
    }

    private sealed class PongMessage
    {
        public DateTimeOffset Time { get; set; }
    }

    private static JsonTypeInfo ResolveJsonTypeInfo(Type type)
    {
        return HelperJsonContext.Default.GetTypeInfo(type)
            ?? throw new InvalidOperationException($"JSON type is not registered: {type.FullName}");
    }

    [JsonSerializable(typeof(HelperEnvelope))]
    [JsonSerializable(typeof(TokenRequest))]
    [JsonSerializable(typeof(TokenResponse))]
    [JsonSerializable(typeof(ScannerManifest))]
    [JsonSerializable(typeof(HelperInfoResponse))]
    [JsonSerializable(typeof(HelperHello))]
    [JsonSerializable(typeof(ScannerState))]
    [JsonSerializable(typeof(LauncherProgress))]
    [JsonSerializable(typeof(HelperErrorMessage))]
    [JsonSerializable(typeof(HelperErrorAction))]
    [JsonSerializable(typeof(HelperDiagnosticsResponse))]
    [JsonSerializable(typeof(HelperStorageSnapshot))]
    [JsonSerializable(typeof(HelperStorageCleanupResult))]
    [JsonSerializable(typeof(StorageInfoResponse))]
    [JsonSerializable(typeof(StorageCleanupResponse))]
    [JsonSerializable(typeof(HelperUpdateProgress))]
    [JsonSerializable(typeof(HelperUpdateResponse))]
    [JsonSerializable(typeof(HelperUpdateTransactionInfo))]
    [JsonSerializable(typeof(HelperUpdateCommitResponse))]
    [JsonSerializable(typeof(PongMessage))]
    [JsonSerializable(typeof(CaptureManifest))]
    [JsonSerializable(typeof(CaptureSupport))]
    [JsonSerializable(typeof(CapturePackage))]
    [JsonSerializable(typeof(CaptureDatamine))]
    [JsonSerializable(typeof(CaptureInstallReceipt))]
    [JsonSerializable(typeof(CaptureInstalledFile))]
    [JsonSerializable(typeof(CaptureActiveEngineRecord))]
    [JsonSerializable(typeof(CaptureState))]
    [JsonSerializable(typeof(CaptureTaskState))]
    [JsonSerializable(typeof(CaptureEngineStatus))]
    [JsonSerializable(typeof(CaptureEnsureProgress))]
    [JsonSerializable(typeof(CaptureReadyResponse))]
    [JsonSerializable(typeof(CaptureStartedResponse))]
    [JsonSerializable(typeof(CaptureStoppedResponse))]
    [JsonSerializable(typeof(CaptureStatusEvent))]
    [JsonSerializable(typeof(CaptureSnapshotEvent))]
    [JsonSerializable(typeof(CaptureStatusResultResponse))]
    [JsonSerializable(typeof(CaptureErrorMessage))]
    [JsonSourceGenerationOptions(
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false)]
    private sealed partial class HelperJsonContext : JsonSerializerContext
    {
    }
}
