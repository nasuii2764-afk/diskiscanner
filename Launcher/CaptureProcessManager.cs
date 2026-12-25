using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Diskiscanner.Helper;

internal sealed class CaptureProcessManager : IDisposable
{
    private const string CaptureDataRootEnvironmentVariable = "ZZZ_CAPTURE_DATA_ROOT";
    private const string ActiveEngineRecordFileName = "active-engine.json";
    private const string LeaseFileName = "lease";
    private const string CancelFileName = "cancel";
    private const string StatusFileName = "status.json";
    private const int DownloadMaxAttempts = 5;
    private const int DownloadProgressIntervalMs = 300;
    private const long DiskSafetyMargin = 100L * 1024 * 1024;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly CaptureManagerOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly Func<Uri> _resolveManifestUrl;
    private readonly Func<CaptureSystemInfo> _systemInfoProvider;
    private readonly ICaptureProcessLauncher _processLauncher;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Version _helperVersion;
    private readonly SemaphoreSlim _ensureGate = new(1, 1);
    private readonly SemaphoreSlim _taskGate = new(1, 1);
    private readonly object _stateLock = new();

    private CaptureManifest? _manifest;
    private string? _installedVersion;
    private string? _installedSupportedGameVersion;
    private string? _installedEntryPath;
    private string? _installedDataminePath;
    private string? _installedNapPath;
    private CaptureTaskState? _activeTask;
    private CaptureTaskSession? _activeSession;
    private LingeringCaptureEngine? _lingeringEngine;
    private CaptureSnapshotEvent? _latestSnapshot;
    private bool _disposed;

    public CaptureProcessManager(CaptureManagerOptions? options = null)
    {
        _options = options ?? new CaptureManagerOptions();
        DataRoot = Path.GetFullPath(_options.CaptureRoot ?? DefaultCaptureDataRoot());
        CaptureRoot = Path.Combine(DataRoot, "capture");
        DownloadsRoot = Path.Combine(CaptureRoot, ".downloads");
        DatamineRoot = Path.Combine(CaptureRoot, ".datamine");
        NapRoot = Path.Combine(CaptureRoot, ".nap");
        TasksRoot = Path.Combine(DataRoot, "capture-tasks");

        if (_options.HttpClient is not null)
        {
            _http = _options.HttpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _http = HelperSecurity.CreateTrustedHttpClient();
            _ownsHttpClient = true;
        }

        _resolveManifestUrl = _options.ResolveManifestUrl
            ?? (() => throw new InvalidOperationException("Capture manifest URL resolver is not configured."));
        _systemInfoProvider = _options.SystemInfoProvider ?? CaptureSecurity.GetCurrentSystemInfo;
        _processLauncher = _options.ProcessLauncher ?? new WindowsCaptureProcessLauncher();
        _clock = _options.Clock ?? (() => DateTimeOffset.UtcNow);
        _helperVersion = _options.HelperVersionOverride ?? Version.Parse(Program.HelperVersion);

        LoadActiveEngineRecord();
    }

    public string DataRoot { get; }
    public string CaptureRoot { get; }
    public string DownloadsRoot { get; }
    public string DatamineRoot { get; }
    public string NapRoot { get; }
    public string TasksRoot { get; }

    public Func<CaptureStatusEvent, CancellationToken, Task>? OnStatus { get; set; }
    public Func<CaptureSnapshotEvent, CancellationToken, Task>? OnSnapshot { get; set; }
    public Func<CaptureErrorMessage, CancellationToken, Task>? OnError { get; set; }

    public bool IsCaptureActive
    {
        get
        {
            lock (_stateLock)
            {
                return _activeSession is not null || CapturePhases.IsActive(_activeTask?.Phase);
            }
        }
    }

    public static string DefaultCaptureDataRoot()
    {
        var configured = Environment.GetEnvironmentVariable(CaptureDataRootEnvironmentVariable);
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Diskiscanner")
            : configured;
    }

    public CaptureState CurrentState()
    {
        CaptureManifest? manifest;
        string? installedVersion;
        string? installedGameVersion;
        string? installedEntryPath;
        CaptureTaskState? activeTask;

        lock (_stateLock)
        {
            manifest = _manifest;
            installedVersion = _installedVersion;
            installedGameVersion = _installedSupportedGameVersion;
            installedEntryPath = _installedEntryPath;
            activeTask = CloneTaskState(_activeTask);
        }

        var systemInfo = _systemInfoProvider();
        var support = CaptureSecurity.EvaluateSystemSupport(systemInfo, manifest?.Support);
        var hasInstalledEntry = !string.IsNullOrWhiteSpace(installedEntryPath) && File.Exists(installedEntryPath);

        return new CaptureState
        {
            Supported = support.Supported,
            UnsupportedReason = support.UnsupportedReason,
            WindowsBuild = systemInfo.IsWindows ? systemInfo.WindowsBuild : null,
            InstalledVersion = hasInstalledEntry ? installedVersion : null,
            SupportedGameVersion = !string.IsNullOrWhiteSpace(manifest?.SupportedGameVersion)
                ? manifest.SupportedGameVersion
                : installedGameVersion,
            ManifestStatus = manifest?.Status,
            ManifestMessage = manifest?.StatusMessage ?? "",
            ActiveTask = activeTask,
        };
    }

    public CaptureStatusResultResponse GetStatusResult(string requestId)
    {
        CaptureSnapshotEvent? latest;
        lock (_stateLock)
        {
            latest = _latestSnapshot;
        }

        return new CaptureStatusResultResponse
        {
            RequestId = requestId,
            Capture = CurrentState(),
            LatestSnapshot = latest,
        };
    }

    public async Task<CaptureReadyResponse> EnsureCaptureAsync(
        string requestId,
        bool forceRepair,
        Func<CaptureEnsureProgress, CancellationToken, Task> report,
        CancellationToken token)
    {
        await _ensureGate.WaitAsync(token);
        try
        {
            var baseSupport = CaptureSecurity.EvaluateSystemSupport(_systemInfoProvider());
            if (!baseSupport.Supported)
            {
                return BuildReadyResponse(requestId, ready: false);
            }

            await report(new CaptureEnsureProgress
            {
                RequestId = requestId,
                Stage = "manifest",
                Message = "패킷 캡처 엔진 버전 목록을 가져오는 중입니다...",
            }, token);

            var manifestUrl = _resolveManifestUrl();
            CaptureManifest manifest;
            try
            {
                HelperSecurity.EnsureTrustedDownloadUri(manifestUrl, "capture manifest");
                manifest = await DownloadManifestAsync(manifestUrl, token)
                    ?? throw new InvalidDataException("Capture manifest is empty.");
                CaptureSecurity.ValidateManifest(manifest, manifestUrl, _helperVersion);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not CaptureFailureException)
            {
                if (ex is InvalidOperationException
                    && ex.Message.Contains("requires helper", StringComparison.OrdinalIgnoreCase))
                {
                    throw new CaptureFailureException(
                        "helper_update_required",
                        "manifest",
                        "스캔 도우미를 업데이트해야 합니다",
                        ex.Message,
                        "패킷 캡처 기능을 쓰려면 먼저 Helper를 최신 버전으로 업데이트하세요.",
                        retryable: false,
                        innerException: ex);
                }

                throw new CaptureFailureException(
                    ex is HttpRequestException ? "capture_manifest_unreachable" : "capture_manifest_invalid",
                    "manifest",
                    ex is HttpRequestException ? "패킷 캡처 엔진 버전 정보를 가져올 수 없습니다" : "패킷 캡처 엔진 버전 정보가 올바르지 않습니다",
                    ex.Message,
                    ex is HttpRequestException ? "네트워크를 확인한 뒤 다시 시도하세요." : "Helper를 업데이트하세요. 문제가 계속되면 로그를 여세요.",
                    retryable: true,
                    innerException: ex);
            }

            lock (_stateLock)
            {
                _manifest = manifest;
            }

            var manifestSupport = CaptureSecurity.EvaluateSystemSupport(_systemInfoProvider(), manifest.Support);
            if (!manifestSupport.Supported)
            {
                return BuildReadyResponse(requestId, ready: false);
            }

            if (!string.Equals(manifest.Status, CaptureManifestStatuses.Ready, StringComparison.Ordinal))
            {
                return BuildReadyResponse(requestId, ready: false);
            }

            var package = manifest.Package
                ?? throw new CaptureFailureException(
                    "capture_manifest_invalid",
                    "manifest",
                    "패킷 캡처 엔진 목록에 설치 파일 정보가 없습니다",
                    "Capture manifest status is ready but package is missing.",
                    "잠시 후 다시 시도하거나 서버의 캡처 목록 설정을 확인하세요.",
                    retryable: true);

            EnsureWritableDirectory(CaptureRoot);
            EnsureWritableDirectory(DownloadsRoot);

            var installDir = HelperSecurity.ResolvePathWithinRoot(CaptureRoot, manifest.EngineVersion);
            var entryPath = HelperSecurity.ResolvePathWithinRoot(installDir, package.Entry);
            var packagePath = HelperSecurity.ResolvePathWithinRoot(
                DownloadsRoot,
                $"capture-{manifest.EngineVersion}-{package.Id}.zip");

            if (forceRepair)
            {
                if (IsCaptureActive)
                {
                    throw CreateCaptureBusyException("지금 패킷 캡처 작업이 실행 중이라 캡처 엔진을 복구할 수 없습니다.");
                }

                ThrowIfLingeringEngineActive();

                SafeDeleteFile(packagePath);
                SafeDeleteFile(packagePath + ".download");
                SafeDeleteDirectory(installDir);
            }

            if (!forceRepair && File.Exists(entryPath))
            {
                var engineVerified = false;
                try
                {
                    await CaptureSecurity.VerifyInstalledEngineAsync(installDir, package, manifest.EngineVersion, token);
                    engineVerified = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    await report(new CaptureEnsureProgress
                    {
                        RequestId = requestId,
                        Stage = "repair",
                        Message = $"패킷 캡처 엔진 무결성 검사에 실패해 자동으로 복구합니다: {ex.Message}",
                        EngineVersion = manifest.EngineVersion,
                        PackageId = package.Id,
                    }, token);
                }

                if (engineVerified)
                {
                    var expectedDataminePath = GetExpectedDataminePath(manifest.Datamine);
                    var expectedNapPath = GetExpectedNapPath(manifest.Nap);
                    var datamineReady = await IsInstalledDatamineValidAsync(manifest.Datamine, expectedDataminePath, token);
                    var napReady = await IsInstalledNapValidAsync(manifest.Nap, expectedNapPath, token);
                    var needsUpdate = !datamineReady
                        || !napReady
                        || !IsActiveEngineRecordCurrent(manifest, entryPath, expectedDataminePath, expectedNapPath);

                    if (needsUpdate)
                    {
                        if (IsCaptureActive)
                        {
                            throw CreateCaptureBusyException("지금 패킷 캡처 작업이 실행 중이라 캡처 프로토콜 데이터를 업데이트할 수 없습니다.");
                        }

                        ThrowIfLingeringEngineActive();
                        var dataminePath = await EnsureDatamineAsync(manifestUrl, manifest.Datamine, requestId, forceRepair: false, report, token);
                        var napPath = await EnsureNapAsync(manifestUrl, manifest.Nap, requestId, forceRepair: false, report, token);
                        CommitInstalledEngine(manifest, package, entryPath, dataminePath, napPath);
                    }

                    await report(new CaptureEnsureProgress
                    {
                        RequestId = requestId,
                        Stage = "ready",
                        Message = "패킷 캡처 엔진이 최신 버전입니다.",
                        EngineVersion = manifest.EngineVersion,
                        PackageId = package.Id,
                        TotalBytes = package.Size,
                        BytesDownloaded = package.Size,
                        Percent = 100,
                    }, token);
                    return BuildReadyResponse(requestId, ready: true);
                }
            }

            if (IsCaptureActive)
            {
                throw CreateCaptureBusyException("지금 패킷 캡처 작업이 실행 중이라 캡처 엔진을 업데이트하거나 설치할 수 없습니다.");
            }

            ThrowIfLingeringEngineActive();

            var packageReady = false;
            if (File.Exists(packagePath))
            {
                try
                {
                    VerifyExpectedSize(packagePath, package.Size, "Capture package");
                    await CaptureSecurity.VerifyFileSha256Async(packagePath, package.Sha256, "Capture package checksum mismatch.", token);
                    packageReady = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    SafeDeleteFile(packagePath);
                    await report(new CaptureEnsureProgress
                    {
                        RequestId = requestId,
                        Stage = "download",
                        Message = $"로컬 패킷 캡처 엔진 설치 파일 검사에 실패해 다시 내려받습니다: {ex.Message}",
                        EngineVersion = manifest.EngineVersion,
                        PackageId = package.Id,
                        TotalBytes = package.Size,
                    }, token);
                }
            }

            if (!packageReady)
            {
                EnsureDiskSpace(checked(package.Size + package.ExpandedSize + DiskSafetyMargin), DownloadsRoot);
                await report(new CaptureEnsureProgress
                {
                    RequestId = requestId,
                    Stage = "download",
                    Message = "패킷 캡처 엔진을 내려받는 중입니다...",
                    EngineVersion = manifest.EngineVersion,
                    PackageId = package.Id,
                    TotalBytes = package.Size,
                }, token);
                await DownloadAndVerifyArtifactAsync(
                    manifestUrl,
                    package.PackageUrls,
                    packagePath,
                    package.Size,
                    package.Sha256,
                    manifest.EngineVersion,
                    package.Id,
                    "capture package",
                    "패킷 캡처 엔진을 내려받는 중입니다...",
                    "패킷 캡처 엔진 다운로드 완료.",
                    requestId,
                    report,
                    token,
                    corruptionCode: "capture_package_corrupt",
                    corruptionTitle: "패킷 캡처 엔진 설치 파일 검증 실패");
            }

            await report(new CaptureEnsureProgress
            {
                RequestId = requestId,
                Stage = "checksum",
                Message = "패킷 캡처 엔진 파일을 검사하는 중입니다...",
                EngineVersion = manifest.EngineVersion,
                PackageId = package.Id,
                TotalBytes = package.Size,
            }, token);

            try
            {
                VerifyExpectedSize(packagePath, package.Size, "Capture package");
                await CaptureSecurity.VerifyFileSha256Async(packagePath, package.Sha256, "Capture package checksum mismatch.", token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SafeDeleteFile(packagePath);
                throw new CaptureFailureException(
                    "capture_package_corrupt",
                    "checksum",
                    "패킷 캡처 엔진 설치 파일 검증 실패",
                    ex.Message,
                    "다시 내려받으세요. Helper가 손상된 캐시를 지우고 다시 설치합니다.",
                    retryable: true,
                    new Dictionary<string, string> { ["packageId"] = package.Id },
                    ex);
            }

            var tempDir = HelperSecurity.ResolvePathWithinRoot(CaptureRoot, manifest.EngineVersion + ".tmp");
            SafeDeleteDirectory(tempDir);
            Directory.CreateDirectory(tempDir);

            await report(new CaptureEnsureProgress
            {
                RequestId = requestId,
                Stage = "extract",
                Message = "패킷 캡처 엔진을 설치하는 중입니다...",
                EngineVersion = manifest.EngineVersion,
                PackageId = package.Id,
                TotalBytes = package.Size,
            }, token);

            try
            {
                var extractedFiles = await CaptureSecurity.ExtractZipSafeAsync(
                    packagePath,
                    tempDir,
                    package.Entry,
                    package.ExpandedSize,
                    token);
                var receipt = new CaptureInstallReceipt
                {
                    EngineVersion = manifest.EngineVersion,
                    PackageId = package.Id,
                    PackageSha256 = package.Sha256.ToLowerInvariant(),
                    Entry = package.Entry,
                    Files = extractedFiles,
                };
                var receiptPath = HelperSecurity.ResolvePathWithinRoot(tempDir, CaptureSecurity.InstallReceiptFileName);
                await WriteAtomicTextAsync(
                    receiptPath,
                    JsonSerializer.Serialize(receipt, CaptureJsonContext.Default.CaptureInstallReceipt),
                    token);
                await CaptureSecurity.VerifyInstalledEngineAsync(tempDir, package, manifest.EngineVersion, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not CaptureFailureException)
            {
                SafeDeleteDirectory(tempDir);
                throw new CaptureFailureException(
                    ex is InvalidDataException ? "capture_package_corrupt" : "capture_install_failed",
                    "install",
                    ex is InvalidDataException ? "패킷 캡처 엔진 설치 파일이 손상되었거나 안전하지 않은 경로가 있습니다" : "패킷 캡처 엔진 설치 실패",
                    ex.Message,
                    "‘다시 내려받아 복구’를 선택하세요. Helper가 임시 파일을 지우고 다시 설치합니다.",
                    retryable: true,
                    new Dictionary<string, string> { ["packageId"] = package.Id },
                    ex);
            }

            SafeDeleteDirectory(installDir);
            Directory.Move(tempDir, installDir);
            SafeDeleteFile(packagePath);

            var installedDataminePath = await EnsureDatamineAsync(manifestUrl, manifest.Datamine, requestId, forceRepair, report, token);
            var installedNapPath = await EnsureNapAsync(manifestUrl, manifest.Nap, requestId, forceRepair, report, token);
            CommitInstalledEngine(manifest, package, entryPath, installedDataminePath, installedNapPath);
            PruneInactiveEngineVersions(manifest.EngineVersion);

            await report(new CaptureEnsureProgress
            {
                RequestId = requestId,
                Stage = "ready",
                Message = "패킷 캡처 엔진 준비 완료.",
                EngineVersion = manifest.EngineVersion,
                PackageId = package.Id,
                TotalBytes = package.Size,
                BytesDownloaded = package.Size,
                Percent = 100,
            }, token);

            return BuildReadyResponse(requestId, ready: true);
        }
        finally
        {
            _ensureGate.Release();
        }
    }

    public async Task<CaptureStartedResponse> StartCaptureAsync(
        string requestId,
        string? mode,
        string? region,
        Func<bool> isOcrScanActive,
        CancellationToken token,
        Func<CaptureStartedResponse, CancellationToken, Task>? onStarted = null)
    {
        if (!CaptureModes.TryNormalize(mode, out var normalizedMode))
        {
            throw new CaptureFailureException(
                "invalid_capture_options",
                "capture",
                "패킷 캡처 모드 인자가 올바르지 않습니다",
                $"지원하지 않는 패킷 캡처 모드입니다: {mode}. once 또는 live만 지원합니다.",
                "once(한 번 캡처) 또는 live(실시간 감시) 모드를 사용하세요.",
                retryable: false);
        }

        if (!CaptureRegions.TryNormalize(region, out var normalizedRegion))
        {
            throw new CaptureFailureException(
                "invalid_capture_options",
                "capture",
                "게임 지역 서버 인자가 올바르지 않습니다",
                $"지원하지 않는 게임 지역 서버입니다: {region}. auto / CN / Asia / America / Europe / TW만 지원합니다.",
                "올바른 지역 서버를 고르거나 auto로 자동 인식하게 하세요.",
                retryable: false);
        }

        await _taskGate.WaitAsync(token);
        try
        {
            CaptureManifest? manifest;
            string? installedVersion;
            string? executablePath;
            string? dataminePath;
            string? napPath;
            bool captureActive;
            LingeringCaptureEngine? lingering;

            lock (_stateLock)
            {
                manifest = _manifest;
                installedVersion = _installedVersion;
                executablePath = _installedEntryPath;
                dataminePath = _installedDataminePath;
                napPath = _installedNapPath;
                captureActive = _activeSession is not null || CapturePhases.IsActive(_activeTask?.Phase);
                lingering = PruneAndGetLingeringEngineLocked();
            }

            var support = CaptureSecurity.EvaluateSystemSupport(_systemInfoProvider(), manifest?.Support);
            if (!support.Supported)
            {
                throw new CaptureFailureException(
                    support.UnsupportedCode ?? "unsupported_os",
                    "preflight",
                    "현재 시스템은 기본 패킷 캡처를 지원하지 않습니다",
                    support.UnsupportedReason ?? CaptureSecurity.UnsupportedWindowsBuildReason,
                    "화면 스캔(OCR)을 사용하세요.",
                    retryable: false);
            }

            if (isOcrScanActive())
            {
                throw new CaptureFailureException(
                    "scanner_busy",
                    "capture",
                    "OCR 스캔이 진행 중입니다",
                    "지금 화면 스캔(OCR) 작업이 실행 중이라 패킷 캡처를 함께 시작할 수 없습니다.",
                    "먼저 OCR 스캔을 중지하거나 끝날 때까지 기다린 뒤 패킷 캡처를 시작하세요.",
                    retryable: true);
            }

            if (captureActive)
            {
                throw CreateCaptureBusyException("이미 패킷 캡처 작업이 진행 중입니다. 다시 시작하지 마세요.");
            }

            if (lingering is not null)
            {
                throw CreateLingeringEngineException(lingering);
            }

            if (manifest is null)
            {
                throw new CaptureFailureException(
                    "capture_not_ready",
                    "prepare",
                    "패킷 캡처 엔진이 아직 준비되지 않았습니다",
                    "먼저 캡처 엔진을 확인하고 준비(ensure_capture)한 뒤 패킷 캡처를 시작하세요.",
                    "다시 연결해 캡처 준비를 실행한 뒤 다시 시도하세요.",
                    retryable: true);
            }

            if (!string.Equals(manifest.Status, CaptureManifestStatuses.Ready, StringComparison.Ordinal))
            {
                var statusMsg = string.IsNullOrWhiteSpace(manifest.StatusMessage)
                    ? $"현재 패킷 캡처 엔진 상태가 {manifest.Status}라 지금은 패킷 캡처를 시작할 수 없습니다."
                    : manifest.StatusMessage;
                throw new CaptureFailureException(
                    "capture_manifest_not_ready",
                    "prepare",
                    "패킷 캡처 엔진을 지금 쓸 수 없습니다",
                    statusMsg,
                    "잠시 후 다시 시도하거나 화면 스캔(OCR)으로 바꾸세요.",
                    retryable: string.Equals(manifest.Status, CaptureManifestStatuses.Updating, StringComparison.Ordinal),
                    new Dictionary<string, string>
                    {
                        ["manifestStatus"] = manifest.Status,
                    });
            }

            if (string.IsNullOrWhiteSpace(executablePath)
                || !File.Exists(executablePath)
                || !string.Equals(installedVersion, manifest.EngineVersion, StringComparison.Ordinal))
            {
                throw new CaptureFailureException(
                    "capture_not_installed",
                    "prepare",
                    "패킷 캡처 엔진이 설치되어 있지 않습니다",
                    "현재 목록과 맞는 패킷 캡처 엔진이 로컬에 설치되어 있지 않습니다. 먼저 캡처 엔진을 준비하세요.",
                    "ensure_capture를 다시 실행해 캡처 엔진을 설치하거나 복구하세요.",
                    retryable: true);
            }

            if (manifest.Datamine is not null && (string.IsNullOrWhiteSpace(dataminePath) || !File.Exists(dataminePath)))
            {
                throw new CaptureFailureException(
                    "capture_not_installed",
                    "prepare",
                    "패킷 캡처 프로토콜 데이터 파일이 없습니다",
                    "패킷 캡처 엔진에 필요한 datamine 파일이 없습니다. 캡처 엔진을 다시 준비하세요.",
                    "ensure_capture를 다시 실행해 캡처 엔진을 복구하세요.",
                    retryable: true);
            }

            if (manifest.Nap is not null && (string.IsNullOrWhiteSpace(napPath) || !File.Exists(napPath)))
            {
                throw new CaptureFailureException(
                    "capture_not_installed",
                    "prepare",
                    "패킷 캡처 프로토콜 난독화 표가 없습니다",
                    "패킷 캡처 엔진에 필요한 nap.json 파일이 없습니다. 캡처 엔진을 다시 준비하세요.",
                    "ensure_capture를 다시 실행해 캡처 엔진을 복구하세요.",
                    retryable: true);
            }

            EnsureWritableDirectory(TasksRoot);
            var taskId = Guid.NewGuid().ToString("D");
            var taskDir = HelperSecurity.ResolvePathWithinRoot(TasksRoot, taskId);
            Directory.CreateDirectory(taskDir);
            PruneTaskDirectories(excludeTaskId: taskId);

            var leasePath = HelperSecurity.ResolvePathWithinRoot(taskDir, LeaseFileName);
            await WriteAtomicTextAsync(leasePath, taskId, token);

            var activeDataminePath = manifest.Datamine is not null ? dataminePath : null;
            var activeNapPath = manifest.Nap is not null ? napPath : null;
            var activePorts = manifest.Ports is { Count: > 0 } ? manifest.Ports : null;
            var arguments = CaptureSecurity.BuildEngineArguments(
                taskDir,
                taskId,
                normalizedRegion,
                normalizedMode,
                activeDataminePath,
                activeNapPath,
                activePorts);
            var launchRequest = new CaptureProcessLaunchRequest(
                ExecutablePath: executablePath,
                Arguments: arguments,
                WorkingDirectory: Path.GetDirectoryName(executablePath) ?? CaptureRoot,
                TaskDirectory: taskDir,
                TaskId: taskId,
                Mode: normalizedMode,
                Region: normalizedRegion,
                DataminePath: activeDataminePath,
                UseShellExecute: true,
                Verb: "runas",
                NapPath: activeNapPath,
                Ports: activePorts);

            ICaptureProcessHandle processHandle;
            try
            {
                processHandle = _processLauncher.Start(launchRequest);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                SafeDeleteFile(leasePath);
                throw new CaptureFailureException(
                    "uac_rejected",
                    "launch",
                    "관리자 권한 승인을 취소했습니다",
                    "Windows 관리자 권한 승인을 취소해 캡처 엔진이 시작되지 않았고 로컬 목록도 바뀌지 않았습니다.",
                    "패킷 캡처 모드는 기본 pktmon을 켜기 위해 Windows 관리자 권한이 필요합니다. 패킷 캡처를 다시 시작하고 UAC 창에서 ‘예’를 누르세요. 화면 스캔(OCR)으로 바꿔도 됩니다.",
                    retryable: true,
                    innerException: ex);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode is 225 or 5 or 1260)
            {
                SafeDeleteFile(leasePath);
                throw new CaptureFailureException(
                    "capture_engine_blocked_by_av",
                    "launch",
                    "보안 소프트웨어가 패킷 캡처 프로그램을 막았을 수 있습니다",
                    $"시스템이 패킷 캡처 엔진 실행을 거부했습니다(Win32 오류 {ex.NativeErrorCode}). 보통 Windows Defender나 백신이 서명되지 않은 권한 상승 캡처 프로그램을 잘못 차단한 경우입니다.",
                    "보안 소프트웨어의 차단 기록을 확인하고 캡처 엔진 폴더를 허용 목록에 넣은 뒤 다시 시도하세요. 보안 설정을 바꾸지 않으려면 관리자 권한이 필요 없는 화면 스캔(OCR)으로 바꾸면 됩니다.",
                    retryable: true,
                    new Dictionary<string, string>
                    {
                        ["win32ErrorCode"] = ex.NativeErrorCode.ToString(),
                    },
                    innerException: ex);
            }
            catch (Exception ex) when (ex is not CaptureFailureException)
            {
                SafeDeleteFile(leasePath);
                throw new CaptureFailureException(
                    "capture_engine_start_failed",
                    "launch",
                    "패킷 캡처 엔진을 시작할 수 없습니다",
                    ex.Message,
                    "캡처 엔진을 복구한 뒤 다시 시도하세요. 문제가 계속되면 로그 폴더를 여세요.",
                    retryable: true,
                    innerException: ex);
            }

            var startedAt = _clock();
            var taskState = new CaptureTaskState
            {
                TaskId = taskId,
                Mode = normalizedMode,
                Region = normalizedRegion,
                Phase = CapturePhases.Preparing,
                Message = "패킷 캡처 엔진을 시작하는 중입니다...",
                Seq = 0,
                SnapshotSeq = 0,
                StartedAt = startedAt,
                UpdatedAt = startedAt,
            };

            var session = new CaptureTaskSession(taskId, taskDir, normalizedMode, normalizedRegion, startedAt, processHandle);
            lock (_stateLock)
            {
                _latestSnapshot = null;
                _activeTask = taskState;
                _activeSession = session;
            }

            HelperLog.Write($"CAPTURE_ENGINE_STARTED taskId={taskId} pid={processHandle.ProcessId?.ToString() ?? "unknown"} mode={normalizedMode} region={normalizedRegion}");

            var startedResponse = new CaptureStartedResponse
            {
                RequestId = requestId,
                TaskId = taskId,
                Mode = normalizedMode,
                Region = normalizedRegion,
                StartedAt = startedAt,
            };

            session.LeaseTask = Task.Run(() => RunLeaseLoopAsync(session), CancellationToken.None);
            if (onStarted is not null)
            {
                try
                {
                    await onStarted(startedResponse, token);
                }
                catch (OperationCanceledException)
                {
                    await StopSessionInternalAsync(session, "start_cancelled", CancellationToken.None);
                    throw;
                }
                catch (Exception ex)
                {
                    HelperLog.Write($"CAPTURE_STARTED_SEND_FAILED taskId={taskId} error={ex.Message}");
                }
            }

            session.MonitorTask = Task.Run(() => RunMonitorLoopAsync(session), CancellationToken.None);
            return startedResponse;
        }
        finally
        {
            _taskGate.Release();
        }
    }

    public async Task<CaptureStoppedResponse> StopCaptureAsync(
        string requestId,
        string? requestedTaskId = null,
        string reason = "user_requested",
        CancellationToken token = default)
    {
        await _taskGate.WaitAsync(token);
        try
        {
            CaptureTaskSession? session;
            lock (_stateLock)
            {
                session = _activeSession;
            }

            if (session is null)
            {
                return new CaptureStoppedResponse
                {
                    RequestId = requestId,
                    TaskId = requestedTaskId ?? "",
                    Reason = "not_running",
                };
            }

            if (!string.IsNullOrWhiteSpace(requestedTaskId)
                && !string.Equals(requestedTaskId, session.TaskId, StringComparison.Ordinal))
            {
                return new CaptureStoppedResponse
                {
                    RequestId = requestId,
                    TaskId = requestedTaskId,
                    Reason = "task_not_found",
                };
            }

            await StopSessionInternalAsync(session, reason, token);
            return new CaptureStoppedResponse
            {
                RequestId = requestId,
                TaskId = session.TaskId,
                Reason = reason,
            };
        }
        finally
        {
            _taskGate.Release();
        }
    }

    public async Task ShutdownAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await StopCaptureAsync("", requestedTaskId: null, reason: "helper_shutdown", CancellationToken.None);
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_SHUTDOWN_FAILED error={ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            StopCaptureAsync("", requestedTaskId: null, reason: "helper_shutdown", CancellationToken.None)
                .Wait(TimeSpan.FromSeconds(8));
        }
        catch
        {
        }

        _disposed = true;
        lock (_stateLock)
        {
            _lingeringEngine?.Dispose();
            _lingeringEngine = null;
        }
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }

        _ensureGate.Dispose();
        _taskGate.Dispose();
    }

    private async Task StopSessionInternalAsync(CaptureTaskSession session, string reason, CancellationToken token)
    {
        session.MarkStopRequested();
        if (!session.TryClaimCleanup(CaptureTaskSession.CleanupOwnerStop))
        {
            // Monitor loop already claimed shutdown/disposal ownership; simply wait for it to finish.
            try { await session.MonitorTask; } catch { }
            try { await session.LeaseTask; } catch { }
            return;
        }

        var cancelPath = HelperSecurity.ResolvePathWithinRoot(session.TaskDir, CancelFileName);
        try
        {
            await WriteAtomicTextAsync(cancelPath, session.TaskId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_CANCEL_WRITE_FAILED taskId={session.TaskId} error={ex.Message}");
        }

        var processExited = false;
        try
        {
            // Wait for actual OS process exit for the full GracefulStopTimeout window
            // rather than breaking early on TerminalTcs (which fires when status.json is written,
            // milliseconds before OS teardown completes).
            processExited = await session.ProcessHandle.WaitForExitAsync(_options.GracefulStopTimeout, token);
        }
        catch (OperationCanceledException)
        {
            if (session.ProcessHandle.TryGetHasExited(out var exitedNow))
            {
                processExited = exitedNow;
            }
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_GRACEFUL_WAIT_FAILED taskId={session.TaskId} error={ex.Message}");
        }

        session.CancelLeaseSafe();
        session.CancelPollSafe();

        try { await session.LeaseTask; } catch { }
        try { await session.MonitorTask; } catch { }

        if (!processExited && session.ProcessHandle.TryGetHasExited(out var exitedAfterLoops))
        {
            processExited = exitedAfterLoops;
        }

        LingeringCaptureEngine? trackedLingering = null;
        if (!processExited)
        {
            var detached = session.DetachProcessHandle();
            if (detached is not null)
            {
                trackedLingering = new LingeringCaptureEngine(session.TaskId, detached, _clock());
                HelperLog.Write($"CAPTURE_ENGINE_STOP_LINGERING taskId={session.TaskId} pid={detached.ProcessId?.ToString() ?? "unknown"} reason={reason}");
            }
        }

        lock (_stateLock)
        {
            if (ReferenceEquals(_activeSession, session))
            {
                _activeSession = null;
                _activeTask = null;
            }

            if (trackedLingering is not null)
            {
                _lingeringEngine?.Dispose();
                _lingeringEngine = trackedLingering;
            }
        }

        session.Dispose();
        if (trackedLingering is not null)
        {
            _ = MonitorLingeringEngineExitAsync(trackedLingering);
        }

        HelperLog.Write($"CAPTURE_ENGINE_STOPPED taskId={session.TaskId} reason={reason} lingering={trackedLingering is not null}");
    }

    private async Task MonitorLingeringEngineExitAsync(LingeringCaptureEngine lingering)
    {
        var maxWait = TimeSpan.FromSeconds(20);
        try
        {
            var exitedFromWait = await lingering.ProcessHandle.WaitForExitAsync(maxWait, CancellationToken.None);
            if (!exitedFromWait && !lingering.ProcessHandle.TryGetHasExited(out _))
            {
                // If WaitForExitAsync returned early (e.g. Win32Exception) and we cannot query
                // process status, wait out the remainder of the 20s lease expiry window so
                // _lingeringEngine is cleared consistently with PruneAndGetLingeringEngineLocked.
                var remaining = maxWait - (_clock() - lingering.StoppedAt);
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, CancellationToken.None);
                }
            }
        }
        catch
        {
        }
        finally
        {
            var shouldClear = false;
            lock (_stateLock)
            {
                if (ReferenceEquals(_lingeringEngine, lingering))
                {
                    var canQuery = lingering.ProcessHandle.TryGetHasExited(out var exited);
                    if ((canQuery && exited)
                        || (!canQuery && _clock() - lingering.StoppedAt >= maxWait))
                    {
                        _lingeringEngine = null;
                        shouldClear = true;
                    }
                }
            }

            if (shouldClear)
            {
                lingering.Dispose();
                HelperLog.Write($"CAPTURE_ENGINE_LINGERING_CLEARED taskId={lingering.TaskId}");
            }
        }
    }

    private async Task RunLeaseLoopAsync(CaptureTaskSession session)
    {
        var leasePath = HelperSecurity.ResolvePathWithinRoot(session.TaskDir, LeaseFileName);
        var interval = _options.LeaseInterval > TimeSpan.Zero ? _options.LeaseInterval : TimeSpan.FromMilliseconds(500);
        while (!session.LeaseCts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, session.LeaseCts.Token);
                if (session.LeaseCts.IsCancellationRequested)
                {
                    break;
                }

                await WriteAtomicTextAsync(leasePath, session.TaskId, session.LeaseCts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                HelperLog.Write($"CAPTURE_LEASE_RENEW_FAILED taskId={session.TaskId} error={ex.Message}");
            }
        }
    }

    private async Task RunMonitorLoopAsync(CaptureTaskSession session)
    {
        var statusPath = HelperSecurity.ResolvePathWithinRoot(session.TaskDir, StatusFileName);
        var interval = _options.StatusPollInterval > TimeSpan.Zero ? _options.StatusPollInterval : TimeSpan.FromMilliseconds(250);
        long lastSeq = 0;
        long lastSnapshotSeq = 0;
        long lastRejectedSnapshotSeq = 0;
        var reachedTerminal = false;

        try
        {
            while (!session.PollCts.IsCancellationRequested)
            {
                var pollOutcome = await PollStatusOnceAsync(
                    session,
                    statusPath,
                    lastSeq,
                    lastSnapshotSeq,
                    lastRejectedSnapshotSeq,
                    session.PollCts.Token);
                lastSeq = pollOutcome.LastSeq;
                lastSnapshotSeq = pollOutcome.LastSnapshotSeq;
                lastRejectedSnapshotSeq = pollOutcome.LastRejectedSnapshotSeq;

                if (pollOutcome.ReachedTerminal)
                {
                    reachedTerminal = true;
                    break;
                }

                if (session.ProcessHandle.TryGetHasExited(out var exited) && exited)
                {
                    var finalOutcome = await PollStatusOnceAsync(
                        session,
                        statusPath,
                        lastSeq,
                        lastSnapshotSeq,
                        lastRejectedSnapshotSeq,
                        CancellationToken.None);
                    lastSeq = finalOutcome.LastSeq;
                    lastSnapshotSeq = finalOutcome.LastSnapshotSeq;
                    lastRejectedSnapshotSeq = finalOutcome.LastRejectedSnapshotSeq;

                    if (finalOutcome.ReachedTerminal)
                    {
                        reachedTerminal = true;
                        break;
                    }

                    if (!session.StopRequested)
                    {
                        var exitCode = session.ProcessHandle.TryGetExitCode(out var code) ? code : -1;
                        var unsignedCode = unchecked((uint)exitCode);
                        var ex = new InvalidOperationException(
                            $"Capture engine exited unexpectedly with code 0x{unsignedCode:X8}.");
                        var diagnosticId = HelperLog.RecordException("capture_engine_exited", "capture", ex);
                        await EmitErrorAsync(new CaptureErrorMessage
                        {
                            TaskId = session.TaskId,
                            Code = "capture_engine_exited",
                            Phase = "capture",
                            Title = "패킷 캡처 엔진이 예기치 않게 종료되었습니다",
                            Message = $"캡처 중에 엔진 프로세스가 먼저 종료되었습니다(종료 코드 0x{unsignedCode:X8}).",
                            Remedy = "패킷 캡처를 다시 시도하세요. 계속되면 로그 폴더를 확인하거나 화면 스캔(OCR)으로 바꾸세요.",
                            Retryable = true,
                            Actions =
                            [
                                new HelperErrorAction { Kind = "retry", Label = "다시 시도" },
                                new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" },
                                new HelperErrorAction { Kind = "copy_diagnostics", Label = "진단 정보 복사" },
                            ],
                            DiagnosticId = diagnosticId,
                            Details = new Dictionary<string, string>
                            {
                                ["exitCode"] = $"0x{unsignedCode:X8}",
                                ["taskId"] = session.TaskId,
                            },
                        }, CancellationToken.None);
                    }

                    reachedTerminal = true;
                    break;
                }

                try
                {
                    await Task.Delay(interval, session.PollCts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!session.StopRequested)
            {
                await EmitErrorAsync(CaptureErrors.FromException(ex, "capture", taskId: session.TaskId), CancellationToken.None);
            }
        }
        finally
        {
            session.TerminalTcs.TrySetResult(reachedTerminal);
            session.CancelLeaseSafe();

            if (session.TryClaimCleanup(CaptureTaskSession.CleanupOwnerMonitor))
            {
                lock (_stateLock)
                {
                    if (ReferenceEquals(_activeSession, session))
                    {
                        _activeSession = null;
                        _activeTask = null;
                    }
                }

                try { await session.LeaseTask; } catch { }
                session.Dispose();
            }
        }
    }

    private async Task<PollStatusOutcome> PollStatusOnceAsync(
        CaptureTaskSession session,
        string statusPath,
        long lastSeq,
        long lastSnapshotSeq,
        long lastRejectedSnapshotSeq,
        CancellationToken token)
    {
        if (!File.Exists(statusPath))
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        byte[] rawBytes;
        try
        {
            rawBytes = await ReadSharedBytesAsync(statusPath, token);
        }
        catch (IOException)
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }
        catch (UnauthorizedAccessException)
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        if (rawBytes.Length == 0)
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        CaptureEngineStatus? status;
        try
        {
            status = JsonSerializer.Deserialize(rawBytes, CaptureJsonContext.Default.CaptureEngineStatus);
        }
        catch (JsonException)
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        if (status is null)
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        if (status.ProtocolVersion != CaptureSecurity.SupportedEngineProtocolVersion)
        {
            HelperLog.Write($"CAPTURE_STATUS_REJECTED taskId={session.TaskId} reason=bad-protocol-version actual={status.ProtocolVersion}");
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        if (!string.Equals(status.TaskId, session.TaskId, StringComparison.Ordinal))
        {
            HelperLog.Write($"CAPTURE_STATUS_REJECTED taskId={session.TaskId} reason=task-id-mismatch actual={status.TaskId}");
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        if (status.Seq <= lastSeq)
        {
            if (status.Seq < lastSeq)
            {
                HelperLog.Write($"CAPTURE_STATUS_REJECTED taskId={session.TaskId} reason=seq-regression actual={status.Seq} last={lastSeq}");
            }

            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        var phase = status.Phase?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(phase))
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, false);
        }

        lastSeq = status.Seq;
        var updatedAt = status.UpdatedAt ?? _clock();
        var effectiveRegion = !string.IsNullOrWhiteSpace(status.Region) ? status.Region : session.Region;
        var effectiveMode = !string.IsNullOrWhiteSpace(status.Mode) ? status.Mode : session.Mode;
        var statusMessage = !string.IsNullOrWhiteSpace(status.Message) ? status.Message : (status.Detail ?? "");

        lock (_stateLock)
        {
            if (_activeTask is not null && string.Equals(_activeTask.TaskId, session.TaskId, StringComparison.Ordinal))
            {
                _activeTask.Phase = phase;
                _activeTask.Message = statusMessage;
                _activeTask.Region = effectiveRegion;
                _activeTask.Mode = effectiveMode;
                _activeTask.Backend = !string.IsNullOrWhiteSpace(status.Backend) ? status.Backend : _activeTask.Backend;
                _activeTask.ImmediateTraffic = status.ImmediateTraffic;
                _activeTask.PacketCount = status.PacketCount;
                _activeTask.Counts = status.Counts?.Clone();
                _activeTask.Integrity = status.Integrity?.Clone();
                _activeTask.Seq = status.Seq;
                _activeTask.UpdatedAt = updatedAt;
            }
        }

        if (!session.StopRequested)
        {
            await EmitStatusAsync(new CaptureStatusEvent
            {
                TaskId = session.TaskId,
                Mode = effectiveMode,
                Region = effectiveRegion,
                Phase = phase,
                Message = statusMessage,
                Detail = status.Detail,
                Backend = status.Backend,
                ImmediateTraffic = status.ImmediateTraffic,
                PacketCount = status.PacketCount,
                Counts = status.Counts?.Clone(),
                Integrity = status.Integrity?.Clone(),
                Seq = status.Seq,
                SnapshotSeq = status.SnapshotSeq,
                UpdatedAt = updatedAt,
                Stats = status.Stats?.Clone(),
                Summary = status.Summary?.Clone(),
            }, CancellationToken.None);
        }

        if (!session.StopRequested
            && (phase == CapturePhases.Succeeded || phase == CapturePhases.Live)
            && status.SnapshotSeq > lastSnapshotSeq
            && status.SnapshotSeq != lastRejectedSnapshotSeq)
        {
            try
            {
                var verified = await ReadAndVerifySnapshotWithRetryAsync(
                    session.TaskDir,
                    status.SnapshotFile,
                    status.SnapshotSha256,
                    token);
                lastSnapshotSeq = status.SnapshotSeq;

                var snapshotEvent = new CaptureSnapshotEvent
                {
                    TaskId = session.TaskId,
                    Mode = effectiveMode,
                    Region = effectiveRegion,
                    Phase = phase,
                    Seq = status.Seq,
                    SnapshotSeq = status.SnapshotSeq,
                    SnapshotSha256 = verified.Sha256,
                    SnapshotBytes = verified.SizeBytes,
                    CapturedAt = _clock(),
                    Counts = status.Counts?.Clone(),
                    Integrity = status.Integrity?.Clone(),
                    Snapshot = verified.Snapshot,
                };

                lock (_stateLock)
                {
                    _latestSnapshot = snapshotEvent;
                    if (_activeTask is not null && string.Equals(_activeTask.TaskId, session.TaskId, StringComparison.Ordinal))
                    {
                        _activeTask.SnapshotSeq = status.SnapshotSeq;
                        _activeTask.UpdatedAt = snapshotEvent.CapturedAt;
                    }
                }

                await EmitSnapshotAsync(snapshotEvent, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastRejectedSnapshotSeq = status.SnapshotSeq;
                await EmitErrorAsync(CaptureErrors.FromException(ex, "snapshot", taskId: session.TaskId), CancellationToken.None);
                if (phase == CapturePhases.Succeeded)
                {
                    return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, ReachedTerminal: true);
                }
            }
        }
        else if (!session.StopRequested
                 && phase == CapturePhases.Succeeded
                 && status.SnapshotSeq == 0
                 && lastSnapshotSeq == 0)
        {
            var missing = new CaptureFailureException(
                "snapshot_missing",
                "snapshot",
                "캡처는 끝났지만 스냅샷이 만들어지지 않았습니다",
                "캡처 엔진은 끝났다고 했지만 스냅샷 데이터가 하나도 만들어지지 않았습니다.",
                "패킷 캡처를 다시 시도하세요. 계속되면 로그 폴더를 확인하세요.",
                retryable: true);
            await EmitErrorAsync(CaptureErrors.FromException(missing, "snapshot", taskId: session.TaskId), CancellationToken.None);
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, ReachedTerminal: true);
        }

        if ((phase == CapturePhases.Failed || phase == CapturePhases.TimedOut) && !session.StopRequested)
        {
            var engineError = BuildEngineFailureError(session.TaskId, phase, status);
            await EmitErrorAsync(engineError, CancellationToken.None);
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, ReachedTerminal: true);
        }

        if (CapturePhases.IsTerminal(phase))
        {
            return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, ReachedTerminal: true);
        }

        return new PollStatusOutcome(lastSeq, lastSnapshotSeq, lastRejectedSnapshotSeq, ReachedTerminal: false);
    }

    private static async Task<VerifiedCaptureSnapshot> ReadAndVerifySnapshotWithRetryAsync(
        string taskDir,
        string? snapshotFile,
        string? expectedSha256,
        CancellationToken token)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                return await CaptureSecurity.ReadAndVerifySnapshotAsync(taskDir, snapshotFile, expectedSha256, token);
            }
            catch (CaptureFailureException ex) when (ex.Code == "snapshot_missing" && attempt < 3)
            {
                await Task.Delay(50, token);
            }
            catch (IOException) when (attempt < 3)
            {
                await Task.Delay(50, token);
            }
        }

        return await CaptureSecurity.ReadAndVerifySnapshotAsync(taskDir, snapshotFile, expectedSha256, token);
    }

    private static CaptureErrorMessage BuildEngineFailureError(string taskId, string phase, CaptureEngineStatus status)
    {
        var isTimedOut = string.Equals(phase, CapturePhases.TimedOut, StringComparison.Ordinal);
        var defaultCode = isTimedOut ? "UNSUPPORTED_VERSION" : "capture_engine_failed";
        var code = !string.IsNullOrWhiteSpace(status.ErrorCode)
            ? status.ErrorCode
            : !string.IsNullOrWhiteSpace(status.Code)
                ? status.Code
                : defaultCode;
        var normalizedCode = code.Trim().ToUpperInvariant();
        var (title, fallbackMessage, remedy) = normalizedCode switch
        {
            "CAPTURE_TIMEOUT" => (
                "패킷 캡처 대기 시간 초과",
                "3분 넘게 기다려도 게임이 거리로 들어가는 것을 감지하지 못해 자동으로 중지했습니다.",
                "먼저 패킷 캡처 시작을 누른 뒤 게임을 열고 거리로 들어가세요. VPN이나 프로세스 프록시 방식 가속기를 켠 경우 일부 모드가 게임 포트 트래픽을 가려서 캡처하지 못할 수 있습니다. 가속기를 잠시 끄고 다시 시도하거나 화면 스캔(OCR)을 사용하세요."),
            "IN_TOWN_TIMEOUT" => (
                "다시 로그인한 것을 감지하지 못했습니다",
                "기다리는 동안 게임이 계속 거리 안에 있어 로그인 화면으로 돌아가 다시 들어오지 않은 것으로 확인되어 자동으로 중지했습니다.",
                "패킷 캡처 다시 시도를 누르고, 게임에서 ESC 메뉴 → 로그인 화면으로 돌아가기 → 게임 다시 들어가기를 차례로 실행하세요."),
            "UNSUPPORTED_VERSION" => (
                "현재 게임 버전은 아직 패킷 캡처를 지원하지 않습니다",
                "게임 로그인 트래픽은 감지했지만 가방 데이터를 해석하지 못했습니다. 게임이 막 업데이트되었을 수 있습니다.",
                "지원 업데이트를 기다리거나, 그동안 화면 스캔(OCR)으로 바꿔 사용하세요."),
            "PKTMON_BUSY" => (
                "시스템 네트워크 감시를 다른 프로그램이 쓰고 있습니다",
                "다른 캡처 도구나 이전에 정상 종료되지 않은 프로세스가 시스템 감시 채널을 쓰고 있습니다.",
                "다른 캡처 도구를 닫거나 이 Helper를 다시 시작한 뒤 시도하세요. 화면 스캔(OCR)을 바로 써도 됩니다."),
            "PERMISSION_DENIED" => (
                "관리자 권한이 없습니다",
                "이 컴퓨터의 네트워크 데이터를 읽는 데 필요한 관리자 권한을 얻지 못했습니다.",
                "시스템 권한 창에서 ‘예’를 누르거나 화면 스캔(OCR)으로 바꾸세요."),
            "SEED_NOT_FOUND" => (
                "로그인 데이터를 감지하지 못했습니다",
                "게임 네트워크 통신은 감지했지만 로그인 때의 초기 데이터를 찾지 못했습니다.",
                "게임 로그인 화면으로 돌아가 다시 들어가거나 게임을 다시 시작한 뒤 시도하세요."),
            "LEASE_EXPIRED" => (
                "패킷 캡처가 자동으로 중지되었습니다",
                "백그라운드 감시 시간이 유효 시간을 넘어 자동으로 중지하고 감시를 풀었습니다.",
                "계속 읽으려면 패킷 캡처 시작을 다시 누르세요."),
            _ when isTimedOut => (
                "패킷 캡처 대기 시간 초과",
                "패킷 캡처 대기 시간이 초과되었습니다. 게임에 다시 로그인했는지 확인하거나 새 버전 프로토콜 지원을 기다리세요.",
                "패킷 캡처를 다시 시도하세요. 문제가 계속되면 로그 폴더를 확인하거나 화면 스캔(OCR)으로 바꾸세요."),
            _ => (
                "패킷 캡처 읽기 실패",
                "캡처 프로그램이 게임 데이터를 읽지 못했습니다.",
                "패킷 캡처를 다시 시도하세요. 문제가 계속되면 로그 폴더를 확인하거나 화면 스캔(OCR)으로 바꾸세요."),
        };
        var rawCandidate = !string.IsNullOrWhiteSpace(status.ErrorMessage)
            ? status.ErrorMessage
            : !string.IsNullOrWhiteSpace(status.Detail)
                ? status.Detail
                : !string.IsNullOrWhiteSpace(status.Message)
                    ? status.Message
                    : "";
        var message = LocalizedMessage(rawCandidate, fallbackMessage);
        var retryable = true;

        if (status.Error is JsonElement errorElement)
        {
            if (errorElement.ValueKind == JsonValueKind.String)
            {
                var text = errorElement.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    message = LocalizedMessage(text, message);
                }
            }
            else if (errorElement.ValueKind == JsonValueKind.Object)
            {
                if (errorElement.TryGetProperty("code", out var codeProp) && codeProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(codeProp.GetString()))
                {
                    code = codeProp.GetString()!;
                }

                if (errorElement.TryGetProperty("title", out var titleProp) && titleProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(titleProp.GetString()))
                {
                    title = titleProp.GetString()!;
                }

                if (errorElement.TryGetProperty("message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(msgProp.GetString()))
                {
                    message = msgProp.GetString()!;
                }

                if (errorElement.TryGetProperty("remedy", out var remedyProp) && remedyProp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(remedyProp.GetString()))
                {
                    remedy = remedyProp.GetString()!;
                }

                if (errorElement.TryGetProperty("retryable", out var retryProp) && retryProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    retryable = retryProp.GetBoolean();
                }
            }
        }

        var diagnosticId = HelperLog.RecordException(code, "capture", new InvalidOperationException(string.IsNullOrWhiteSpace(rawCandidate) ? message : rawCandidate));
        var actions = new List<HelperErrorAction>();
        if (normalizedCode == "UNSUPPORTED_VERSION")
        {
            actions.Add(new HelperErrorAction { Kind = "switch_to_ocr", Label = "화면 스캔(OCR)으로 전환" });
            if (retryable)
            {
                actions.Add(new HelperErrorAction { Kind = "retry", Label = "패킷 캡처 다시 시도" });
            }
        }
        else
        {
            if (retryable)
            {
                actions.Add(new HelperErrorAction { Kind = "retry", Label = "패킷 캡처 다시 시도" });
            }

            if (normalizedCode is "CAPTURE_TIMEOUT" or "IN_TOWN_TIMEOUT" or "PKTMON_BUSY" or "PERMISSION_DENIED" or "SEED_NOT_FOUND")
            {
                actions.Add(new HelperErrorAction { Kind = "switch_to_ocr", Label = "화면 스캔(OCR)으로 전환" });
            }
        }

        actions.Add(new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" });
        actions.Add(new HelperErrorAction { Kind = "copy_diagnostics", Label = "진단 정보 복사" });

        var details = new Dictionary<string, string> { ["taskId"] = taskId };
        if (!string.IsNullOrWhiteSpace(rawCandidate) && !string.Equals(rawCandidate, message, StringComparison.Ordinal))
        {
            details["rawMessage"] = rawCandidate;
        }

        return new CaptureErrorMessage
        {
            TaskId = taskId,
            Code = code,
            Phase = "capture",
            Title = title,
            Message = message,
            Remedy = remedy,
            Retryable = retryable,
            Actions = actions,
            DiagnosticId = diagnosticId,
            Details = details,
        };
    }

    // 엔진이 보내는 원문이 한국어일 때만 그대로 보여 주고, 아니면 한국어 기본 문구를 쓴다.
    private static string LocalizedMessage(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        foreach (var ch in raw)
        {
            if (ch is >= '\uAC00' and <= '\uD7A3') return raw;
        }
        return fallback;
    }

    private async Task<string?> EnsureDatamineAsync(
        Uri manifestUrl,
        CaptureDatamine? datamine,
        string requestId,
        bool forceRepair,
        Func<CaptureEnsureProgress, CancellationToken, Task> report,
        CancellationToken token)
    {
        if (datamine is null)
        {
            return null;
        }

        EnsureWritableDirectory(DatamineRoot);
        var versionDir = HelperSecurity.ResolvePathWithinRoot(DatamineRoot, datamine.Version);
        var dataminePath = HelperSecurity.ResolvePathWithinRoot(versionDir, CaptureSecurity.DatamineFileName);

        if (forceRepair)
        {
            SafeDeleteDirectory(versionDir);
        }

        if (!forceRepair && File.Exists(dataminePath))
        {
            try
            {
                await CaptureSecurity.VerifyInstalledDatamineAsync(dataminePath, datamine, token);
                return dataminePath;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SafeDeleteFile(dataminePath);
            }
        }

        Directory.CreateDirectory(versionDir);
        var downloadPath = HelperSecurity.ResolvePathWithinRoot(
            DownloadsRoot,
            $"datamine-{datamine.Version}.json");
        SafeDeleteFile(downloadPath);
        SafeDeleteFile(downloadPath + ".download");

        await DownloadAndVerifyArtifactAsync(
            manifestUrl,
            datamine.Urls,
            downloadPath,
            datamine.Size,
            datamine.Sha256,
            datamine.Version,
            "datamine",
            "capture datamine",
            "패킷 캡처 프로토콜 데이터를 내려받는 중입니다...",
            "패킷 캡처 프로토콜 데이터 다운로드 완료.",
            requestId,
            report,
            token,
            corruptionCode: "capture_datamine_corrupt",
            corruptionTitle: "패킷 캡처 프로토콜 데이터 검증 실패");

        try
        {
            await CaptureSecurity.VerifyInstalledDatamineAsync(downloadPath, datamine, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SafeDeleteFile(downloadPath);
            throw new CaptureFailureException(
                "capture_datamine_corrupt",
                "checksum",
                "패킷 캡처 프로토콜 데이터 검증 실패",
                ex.Message,
                "다시 내려받으세요. 문제가 계속되면 로그 폴더를 여세요.",
                retryable: true,
                innerException: ex);
        }

        MoveCompletedFile(downloadPath, dataminePath);
        PruneInactiveDatamineVersions(datamine.Version);
        return dataminePath;
    }

    private async Task<string?> EnsureNapAsync(
        Uri manifestUrl,
        CaptureDatamine? nap,
        string requestId,
        bool forceRepair,
        Func<CaptureEnsureProgress, CancellationToken, Task> report,
        CancellationToken token)
    {
        if (nap is null)
        {
            return null;
        }

        EnsureWritableDirectory(NapRoot);
        var versionDir = HelperSecurity.ResolvePathWithinRoot(NapRoot, nap.Version);
        var napPath = HelperSecurity.ResolvePathWithinRoot(versionDir, CaptureSecurity.NapFileName);

        if (forceRepair)
        {
            SafeDeleteDirectory(versionDir);
        }

        if (!forceRepair && File.Exists(napPath))
        {
            try
            {
                await CaptureSecurity.VerifyInstalledNapAsync(napPath, nap, token);
                return napPath;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SafeDeleteFile(napPath);
            }
        }

        Directory.CreateDirectory(versionDir);
        var downloadPath = HelperSecurity.ResolvePathWithinRoot(
            DownloadsRoot,
            $"nap-{nap.Version}.json");
        SafeDeleteFile(downloadPath);
        SafeDeleteFile(downloadPath + ".download");

        await DownloadAndVerifyArtifactAsync(
            manifestUrl,
            nap.Urls,
            downloadPath,
            nap.Size,
            nap.Sha256,
            nap.Version,
            "nap",
            "capture nap",
            "패킷 캡처 프로토콜 난독화 표를 내려받는 중입니다...",
            "패킷 캡처 프로토콜 난독화 표 다운로드 완료.",
            requestId,
            report,
            token,
            corruptionCode: "capture_datamine_corrupt",
            corruptionTitle: "패킷 캡처 프로토콜 난독화 표 검증 실패");

        try
        {
            await CaptureSecurity.VerifyInstalledNapAsync(downloadPath, nap, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SafeDeleteFile(downloadPath);
            throw new CaptureFailureException(
                "capture_datamine_corrupt",
                "checksum",
                "패킷 캡처 프로토콜 난독화 표 검증 실패",
                ex.Message,
                "다시 내려받으세요. 문제가 계속되면 로그 폴더를 여세요.",
                retryable: true,
                innerException: ex);
        }

        MoveCompletedFile(downloadPath, napPath);
        PruneInactiveNapVersions(nap.Version);
        return napPath;
    }

    private string? GetExpectedDataminePath(CaptureDatamine? datamine)
    {
        if (datamine is null)
        {
            return null;
        }

        var versionDir = HelperSecurity.ResolvePathWithinRoot(DatamineRoot, datamine.Version);
        return HelperSecurity.ResolvePathWithinRoot(versionDir, CaptureSecurity.DatamineFileName);
    }

    private string? GetExpectedNapPath(CaptureDatamine? nap)
    {
        if (nap is null)
        {
            return null;
        }

        var versionDir = HelperSecurity.ResolvePathWithinRoot(NapRoot, nap.Version);
        return HelperSecurity.ResolvePathWithinRoot(versionDir, CaptureSecurity.NapFileName);
    }

    private static async Task<bool> IsInstalledDatamineValidAsync(
        CaptureDatamine? datamine,
        string? dataminePath,
        CancellationToken token)
    {
        if (datamine is null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(dataminePath) || !File.Exists(dataminePath))
        {
            return false;
        }

        try
        {
            await CaptureSecurity.VerifyInstalledDatamineAsync(dataminePath, datamine, token);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<bool> IsInstalledNapValidAsync(
        CaptureDatamine? nap,
        string? napPath,
        CancellationToken token)
    {
        if (nap is null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(napPath) || !File.Exists(napPath))
        {
            return false;
        }

        try
        {
            await CaptureSecurity.VerifyInstalledNapAsync(napPath, nap, token);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private bool IsActiveEngineRecordCurrent(
        CaptureManifest manifest,
        string entryPath,
        string? dataminePath,
        string? napPath)
    {
        lock (_stateLock)
        {
            return string.Equals(_installedVersion, manifest.EngineVersion, StringComparison.Ordinal)
                && string.Equals(_installedSupportedGameVersion, manifest.SupportedGameVersion, StringComparison.Ordinal)
                && string.Equals(_installedEntryPath, entryPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_installedDataminePath, dataminePath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_installedNapPath, napPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task<CaptureManifest?> DownloadManifestAsync(Uri url, CancellationToken token)
    {
        using var response = await HelperSecurity.SendWithTrustedRedirectsAsync(
            _http,
            url,
            hopUri => new HttpRequestMessage(HttpMethod.Get, hopUri),
            HttpCompletionOption.ResponseContentRead,
            "capture manifest",
            token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        return await JsonSerializer.DeserializeAsync(stream, CaptureJsonContext.Default.CaptureManifest, token);
    }

    private async Task DownloadAndVerifyArtifactAsync(
        Uri manifestUrl,
        List<string> rawUrls,
        string destination,
        long expectedSize,
        string expectedSha256,
        string version,
        string packageId,
        string uriPurpose,
        string downloadingMessage,
        string completedMessage,
        string requestId,
        Func<CaptureEnsureProgress, CancellationToken, Task> report,
        CancellationToken token,
        string? corruptionCode = null,
        string? corruptionTitle = null)
    {
        var urls = ResolveArtifactUrls(manifestUrl, rawUrls, uriPurpose).ToList();
        if (urls.Count == 0)
        {
            throw new InvalidOperationException($"{uriPurpose} URL is missing.");
        }

        var errors = new List<string>();
        var sawCorruption = false;
        var sawNetworkFailure = false;
        foreach (var artifactUrl in urls)
        {
            try
            {
                await DownloadFileAsync(
                    artifactUrl,
                    destination,
                    expectedSize,
                    version,
                    packageId,
                    uriPurpose,
                    downloadingMessage,
                    completedMessage,
                    requestId,
                    report,
                    token);
                VerifyExpectedSize(destination, expectedSize, uriPurpose);
                await CaptureSecurity.VerifyFileSha256Async(destination, expectedSha256, $"{uriPurpose} checksum mismatch.", token);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (ex is InvalidDataException)
                {
                    sawCorruption = true;
                }
                else
                {
                    sawNetworkFailure = true;
                }

                errors.Add($"{artifactUrl}: {ex.Message}");
                SafeDeleteFile(destination);
                SafeDeleteFile(destination + ".download");
            }
        }

        if (sawCorruption && !sawNetworkFailure && !string.IsNullOrWhiteSpace(corruptionCode))
        {
            throw new CaptureFailureException(
                corruptionCode,
                "checksum",
                corruptionTitle ?? "파일 검증 실패",
                $"모든 다운로드 주소의 검증에 실패했습니다: {string.Join(" | ", errors)}",
                "구성 요소를 다시 내려받아 복구하세요. 문제가 계속되면 로그 폴더를 여세요.",
                retryable: true,
                new Dictionary<string, string> { ["packageId"] = packageId });
        }

        throw new CaptureFailureException(
            "capture_download_failed",
            "download",
            "패킷 캡처 엔진 다운로드 실패",
            $"모든 다운로드 주소에 실패했습니다: {string.Join(" | ", errors)}",
            "네트워크를 확인한 뒤 다시 시도하세요. Helper가 모든 대체 주소를 다시 시도합니다.",
            retryable: true,
            new Dictionary<string, string> { ["packageId"] = packageId });
    }

    private async Task DownloadFileAsync(
        Uri url,
        string destination,
        long expectedSize,
        string version,
        string packageId,
        string uriPurpose,
        string downloadingMessage,
        string completedMessage,
        string requestId,
        Func<CaptureEnsureProgress, CancellationToken, Task> report,
        CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp = destination + ".download";
        var stopwatch = Stopwatch.StartNew();
        Exception? lastError = null;

        for (var attempt = 1; attempt <= DownloadMaxAttempts; attempt++)
        {
            var existingBytes = File.Exists(temp) ? new FileInfo(temp).Length : 0L;
            if (expectedSize > 0 && existingBytes == expectedSize)
            {
                await report(BuildDownloadProgress(requestId, version, packageId, url, existingBytes, expectedSize, stopwatch, attempt, completedMessage), token);
                MoveCompletedFile(temp, destination);
                return;
            }

            if (expectedSize > 0 && existingBytes > expectedSize)
            {
                SafeDeleteFile(temp);
                existingBytes = 0;
            }

            try
            {
                using var response = await HelperSecurity.SendWithTrustedRedirectsAsync(
                    _http,
                    url,
                    hopUri =>
                    {
                        var request = new HttpRequestMessage(HttpMethod.Get, hopUri);
                        if (existingBytes > 0)
                        {
                            request.Headers.Range = new RangeHeaderValue(existingBytes, null);
                        }

                        return request;
                    },
                    HttpCompletionOption.ResponseHeadersRead,
                    uriPurpose,
                    token);
                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable
                    && expectedSize > 0
                    && existingBytes == expectedSize)
                {
                    await report(BuildDownloadProgress(requestId, version, packageId, url, existingBytes, expectedSize, stopwatch, attempt, completedMessage), token);
                    MoveCompletedFile(temp, destination);
                    return;
                }

                if (existingBytes > 0 && response.StatusCode == HttpStatusCode.OK)
                {
                    SafeDeleteFile(temp);
                    existingBytes = 0;
                }

                response.EnsureSuccessStatusCode();
                var responseLength = response.Content.Headers.ContentLength ?? 0;
                var totalBytes = expectedSize > 0 ? expectedSize : existingBytes + responseLength;
                await report(BuildDownloadProgress(requestId, version, packageId, url, existingBytes, totalBytes, stopwatch, attempt, downloadingMessage), token);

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
                        if (expectedSize > 0 && downloaded > expectedSize)
                        {
                            throw new InvalidDataException($"{uriPurpose} exceeded declared size.");
                        }

                        if (lastReport.ElapsedMilliseconds >= DownloadProgressIntervalMs
                            || (totalBytes > 0 && downloaded >= totalBytes))
                        {
                            await report(BuildDownloadProgress(requestId, version, packageId, url, downloaded, totalBytes, stopwatch, attempt, downloadingMessage), token);
                            lastReport.Restart();
                        }
                    }

                    await output.FlushAsync(token);
                }

                await report(BuildDownloadProgress(requestId, version, packageId, url, downloaded, totalBytes, stopwatch, attempt, completedMessage), token);
                MoveCompletedFile(temp, destination);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex;
                if (ex is InvalidDataException or InvalidOperationException)
                {
                    SafeDeleteFile(temp);
                    throw;
                }

                var downloaded = File.Exists(temp) ? new FileInfo(temp).Length : 0L;
                if (expectedSize > 0 && downloaded == expectedSize)
                {
                    await report(BuildDownloadProgress(requestId, version, packageId, url, downloaded, expectedSize, stopwatch, attempt, completedMessage), token);
                    MoveCompletedFile(temp, destination);
                    return;
                }

                if (attempt >= DownloadMaxAttempts)
                {
                    break;
                }

                await report(BuildDownloadProgress(
                    requestId,
                    version,
                    packageId,
                    url,
                    downloaded,
                    expectedSize,
                    stopwatch,
                    attempt + 1,
                    $"다운로드 연결이 끊겨 {attempt + 1}/{DownloadMaxAttempts}번째로 다시 시도합니다..."), token);
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(4000, attempt * 500)), token);
            }
        }

        SafeDeleteFile(temp);
        throw new IOException($"{uriPurpose} download failed after {DownloadMaxAttempts} attempts: {lastError?.Message}", lastError);
    }

    private static CaptureEnsureProgress BuildDownloadProgress(
        string requestId,
        string version,
        string packageId,
        Uri url,
        long downloaded,
        long total,
        Stopwatch stopwatch,
        int attempt,
        string message)
    {
        var seconds = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
        double? percent = total > 0 ? Math.Clamp(downloaded * 100d / total, 0d, 100d) : null;
        return new CaptureEnsureProgress
        {
            RequestId = requestId,
            Stage = "download",
            Message = message,
            EngineVersion = version,
            PackageId = packageId,
            Url = url.ToString(),
            BytesDownloaded = Math.Max(0, downloaded),
            TotalBytes = total > 0 ? total : null,
            Percent = percent,
            BytesPerSecond = Math.Max(0, downloaded / seconds),
            Attempt = attempt,
            MaxAttempts = DownloadMaxAttempts,
        };
    }

    private static IEnumerable<Uri> ResolveArtifactUrls(Uri manifestUrl, List<string> rawUrls, string purpose)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawUrl in rawUrls)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
            {
                continue;
            }

            var resolved = new Uri(manifestUrl, rawUrl.Trim());
            HelperSecurity.EnsureTrustedDownloadUri(resolved, purpose);
            if (seen.Add(resolved.AbsoluteUri))
            {
                yield return resolved;
            }
        }
    }

    private void CommitInstalledEngine(
        CaptureManifest manifest,
        CapturePackage package,
        string entryPath,
        string? dataminePath,
        string? napPath)
    {
        var record = new CaptureActiveEngineRecord
        {
            EngineVersion = manifest.EngineVersion,
            SupportedGameVersion = manifest.SupportedGameVersion,
            PackageId = package.Id,
            Entry = package.Entry,
            DatamineFile = dataminePath is not null ? Path.GetRelativePath(CaptureRoot, dataminePath) : null,
            NapFile = napPath is not null ? Path.GetRelativePath(CaptureRoot, napPath) : null,
        };

        Directory.CreateDirectory(CaptureRoot);
        var recordPath = Path.Combine(CaptureRoot, ActiveEngineRecordFileName);
        WriteAtomicTextSync(recordPath, JsonSerializer.Serialize(record, CaptureJsonContext.Default.CaptureActiveEngineRecord));

        lock (_stateLock)
        {
            _installedVersion = manifest.EngineVersion;
            _installedSupportedGameVersion = manifest.SupportedGameVersion;
            _installedEntryPath = entryPath;
            _installedDataminePath = dataminePath;
            _installedNapPath = napPath;
        }
    }

    private void LoadActiveEngineRecord()
    {
        var recordPath = Path.Combine(CaptureRoot, ActiveEngineRecordFileName);
        if (!File.Exists(recordPath))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(recordPath);
            var record = JsonSerializer.Deserialize(json, CaptureJsonContext.Default.CaptureActiveEngineRecord);
            if (record is null
                || !HelperSecurity.IsSafeVersionSegment(record.EngineVersion)
                || !HelperSecurity.IsSafeEntryName(record.Entry))
            {
                return;
            }

            var installDir = HelperSecurity.ResolvePathWithinRoot(CaptureRoot, record.EngineVersion);
            var entryPath = HelperSecurity.ResolvePathWithinRoot(installDir, record.Entry);
            if (!File.Exists(entryPath))
            {
                return;
            }

            string? dataminePath = null;
            if (!string.IsNullOrWhiteSpace(record.DatamineFile))
            {
                var candidate = HelperSecurity.ResolvePathWithinRoot(CaptureRoot, record.DatamineFile);
                if (File.Exists(candidate))
                {
                    dataminePath = candidate;
                }
            }

            string? napPath = null;
            if (!string.IsNullOrWhiteSpace(record.NapFile))
            {
                var candidate = HelperSecurity.ResolvePathWithinRoot(CaptureRoot, record.NapFile);
                if (File.Exists(candidate))
                {
                    napPath = candidate;
                }
            }

            lock (_stateLock)
            {
                _installedVersion = record.EngineVersion;
                _installedSupportedGameVersion = string.IsNullOrWhiteSpace(record.SupportedGameVersion)
                    ? null
                    : record.SupportedGameVersion;
                _installedEntryPath = entryPath;
                _installedDataminePath = dataminePath;
                _installedNapPath = napPath;
            }
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_ACTIVE_RECORD_LOAD_FAILED error={ex.Message}");
        }
    }

    internal void PruneTaskDirectories(string? excludeTaskId = null)
    {
        if (!Directory.Exists(TasksRoot))
        {
            return;
        }

        var nowUtc = _clock().UtcDateTime;
        var cutoffUtc = nowUtc - _options.TaskRetentionAge;
        var maxRetained = Math.Max(1, _options.MaxRetainedTaskDirectories);
        var maxRetainedOthers = string.IsNullOrWhiteSpace(excludeTaskId) ? maxRetained : Math.Max(0, maxRetained - 1);

        var candidates = new List<(string Path, DateTime LastWriteUtc)>();
        foreach (var dir in Directory.EnumerateDirectories(TasksRoot))
        {
            var name = Path.GetFileName(dir);
            if (!string.IsNullOrWhiteSpace(excludeTaskId)
                && string.Equals(name, excludeTaskId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DateTime modifiedUtc;
            try
            {
                modifiedUtc = Directory.GetLastWriteTimeUtc(dir);
            }
            catch
            {
                modifiedUtc = DateTime.MinValue;
            }

            candidates.Add((dir, modifiedUtc));
        }

        var kept = 0;
        foreach (var candidate in candidates.OrderByDescending(item => item.LastWriteUtc))
        {
            if (candidate.LastWriteUtc < cutoffUtc || kept >= maxRetainedOthers)
            {
                SafeDeleteDirectory(candidate.Path);
            }
            else
            {
                kept++;
            }
        }
    }

    private void PruneInactiveEngineVersions(string activeEngineVersion)
    {
        if (!Directory.Exists(CaptureRoot))
        {
            return;
        }

        foreach (var dir in Directory.EnumerateDirectories(CaptureRoot))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.')
                || string.Equals(name, activeEngineVersion, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            SafeDeleteDirectory(dir);
        }
    }

    private void PruneInactiveDatamineVersions(string activeDatamineVersion)
    {
        if (!Directory.Exists(DatamineRoot))
        {
            return;
        }

        foreach (var dir in Directory.EnumerateDirectories(DatamineRoot))
        {
            var name = Path.GetFileName(dir);
            if (string.Equals(name, activeDatamineVersion, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            SafeDeleteDirectory(dir);
        }
    }

    private void PruneInactiveNapVersions(string activeNapVersion)
    {
        if (!Directory.Exists(NapRoot))
        {
            return;
        }

        foreach (var dir in Directory.EnumerateDirectories(NapRoot))
        {
            var name = Path.GetFileName(dir);
            if (string.Equals(name, activeNapVersion, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            SafeDeleteDirectory(dir);
        }
    }

    private LingeringCaptureEngine? PruneAndGetLingeringEngineLocked()
    {
        var lingering = _lingeringEngine;
        if (lingering is null)
        {
            return null;
        }

        if (lingering.ProcessHandle.TryGetHasExited(out var exited))
        {
            if (exited)
            {
                _lingeringEngine = null;
                lingering.Dispose();
                return null;
            }

            return lingering;
        }

        // If handle status cannot be queried, release after the engine lease expiry window (20s).
        if (_clock() - lingering.StoppedAt >= TimeSpan.FromSeconds(20))
        {
            _lingeringEngine = null;
            lingering.Dispose();
            return null;
        }

        return lingering;
    }

    private void ThrowIfLingeringEngineActive()
    {
        LingeringCaptureEngine? lingering;
        lock (_stateLock)
        {
            lingering = PruneAndGetLingeringEngineLocked();
        }

        if (lingering is not null)
        {
            throw CreateLingeringEngineException(lingering);
        }
    }

    private static CaptureFailureException CreateLingeringEngineException(LingeringCaptureEngine lingering)
    {
        return new CaptureFailureException(
            "capture_engine_stopping",
            "capture",
            "이전 패킷 캡처 엔진이 종료되는 중입니다",
            "이전 캡처 프로세스가 아직 Windows 네트워크 감시를 푸는 중입니다. 몇 초 뒤 다시 시도하세요.",
            "보통 3~15초 안에 자동으로 풀립니다. 오래 걸리면 이 Helper를 다시 시작하거나 화면 스캔(OCR)으로 바꾸세요.",
            retryable: true,
            new Dictionary<string, string>
            {
                ["previousTaskId"] = lingering.TaskId,
            });
    }

    private CaptureReadyResponse BuildReadyResponse(string requestId, bool ready)
    {
        var state = CurrentState();
        return new CaptureReadyResponse
        {
            RequestId = requestId,
            Ready = ready,
            Supported = state.Supported,
            UnsupportedReason = state.UnsupportedReason,
            EngineVersion = state.InstalledVersion,
            InstalledVersion = state.InstalledVersion,
            SupportedGameVersion = state.SupportedGameVersion,
            ManifestStatus = state.ManifestStatus,
            ManifestMessage = state.ManifestMessage,
            Capture = state,
        };
    }

    private async Task EmitStatusAsync(CaptureStatusEvent payload, CancellationToken token)
    {
        var handler = OnStatus;
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler(payload, token);
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_STATUS_EMIT_FAILED taskId={payload.TaskId} error={ex.Message}");
        }
    }

    private async Task EmitSnapshotAsync(CaptureSnapshotEvent payload, CancellationToken token)
    {
        var handler = OnSnapshot;
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler(payload, token);
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_SNAPSHOT_EMIT_FAILED taskId={payload.TaskId} error={ex.Message}");
        }
    }

    private async Task EmitErrorAsync(CaptureErrorMessage payload, CancellationToken token)
    {
        var handler = OnError;
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler(payload, token);
        }
        catch (Exception ex)
        {
            HelperLog.Write($"CAPTURE_ERROR_EMIT_FAILED code={payload.Code} error={ex.Message}");
        }
    }

    private static CaptureFailureException CreateCaptureBusyException(string message)
    {
        return new CaptureFailureException(
            "capture_busy",
            "capture",
            "이미 패킷 캡처 작업이 실행 중입니다",
            message,
            "현재 패킷 캡처 작업이 끝날 때까지 기다리거나 먼저 중지한 뒤 다시 시도하세요.",
            retryable: true);
    }

    private static CaptureTaskState? CloneTaskState(CaptureTaskState? source)
    {
        if (source is null)
        {
            return null;
        }

        return new CaptureTaskState
        {
            TaskId = source.TaskId,
            Mode = source.Mode,
            Region = source.Region,
            Phase = source.Phase,
            Message = source.Message,
            Backend = source.Backend,
            ImmediateTraffic = source.ImmediateTraffic,
            PacketCount = source.PacketCount,
            Counts = source.Counts?.Clone(),
            Integrity = source.Integrity?.Clone(),
            Seq = source.Seq,
            SnapshotSeq = source.SnapshotSeq,
            StartedAt = source.StartedAt,
            UpdatedAt = source.UpdatedAt,
        };
    }

    private static void EnsureWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok", Utf8NoBom);
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CaptureFailureException(
                "cache_unwritable",
                "preflight",
                "패킷 캡처 엔진 폴더에 쓸 수 없습니다",
                $"Helper가 캡처 폴더에 쓸 수 없습니다: {directory}",
                "디스크 권한, 보안 소프트웨어 차단, 제어된 폴더 액세스 설정을 확인하세요.",
                retryable: true,
                new Dictionary<string, string> { ["directory"] = directory },
                ex);
        }
    }

    private static void EnsureDiskSpace(long requiredBytes, string directory)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(directory))
            ?? throw new InvalidOperationException("Cannot resolve capture cache drive.");
        var available = new DriveInfo(root).AvailableFreeSpace;
        if (available < requiredBytes)
        {
            throw new CaptureFailureException(
                "disk_insufficient",
                "preflight",
                "디스크 공간이 부족합니다",
                $"캡처 엔진을 준비하려면 최소 {requiredBytes / (1024 * 1024)} MB의 여유 공간이 필요하지만 현재 {available / (1024 * 1024)} MB입니다.",
                "디스크 공간을 확보한 뒤 다시 시도하세요.",
                retryable: true,
                new Dictionary<string, string>
                {
                    ["requiredBytes"] = requiredBytes.ToString(),
                    ["availableBytes"] = available.ToString(),
                });
        }
    }

    private static void VerifyExpectedSize(string path, long expectedSize, string label)
    {
        if (expectedSize > 0)
        {
            var actualSize = new FileInfo(path).Length;
            if (actualSize != expectedSize)
            {
                throw new InvalidDataException($"{label} size mismatch. Expected {expectedSize}, got {actualSize}.");
            }
        }
    }

    private static async Task<byte[]> ReadSharedBytesAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 16 * 1024,
            useAsync: true);
        await using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, token);
        return memory.ToArray();
    }

    private static async Task WriteAtomicTextAsync(string path, string content, CancellationToken token)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temp, content, Utf8NoBom, token);
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    File.Move(temp, path, overwrite: true);
                    return;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 5)
                {
                    await Task.Delay(20 * attempt, token);
                }
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            SafeDeleteFile(temp);
        }
    }

    private static void WriteAtomicTextSync(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, content, Utf8NoBom);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            SafeDeleteFile(temp);
        }
    }

    private static void MoveCompletedFile(string source, string destination)
    {
        if (File.Exists(destination))
        {
            File.Delete(destination);
        }

        File.Move(source, destination);
    }

    private static void SafeDeleteFile(string path)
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

    private static void SafeDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }

    private sealed record PollStatusOutcome(
        long LastSeq,
        long LastSnapshotSeq,
        long LastRejectedSnapshotSeq,
        bool ReachedTerminal);

    private sealed class LingeringCaptureEngine : IDisposable
    {
        private int _disposed;

        public LingeringCaptureEngine(string taskId, ICaptureProcessHandle processHandle, DateTimeOffset stoppedAt)
        {
            TaskId = taskId;
            ProcessHandle = processHandle;
            StoppedAt = stoppedAt;
        }

        public string TaskId { get; }
        public ICaptureProcessHandle ProcessHandle { get; }
        public DateTimeOffset StoppedAt { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            ProcessHandle.Dispose();
        }
    }

    private sealed class CaptureTaskSession : IDisposable
    {
        public const int CleanupOwnerMonitor = 1;
        public const int CleanupOwnerStop = 2;

        private int _stopRequested;
        private int _cleanupOwner;
        private int _disposed;
        private ICaptureProcessHandle? _ownedProcessHandle;

        public CaptureTaskSession(
            string taskId,
            string taskDir,
            string mode,
            string region,
            DateTimeOffset startedAt,
            ICaptureProcessHandle processHandle)
        {
            TaskId = taskId;
            TaskDir = taskDir;
            Mode = mode;
            Region = region;
            StartedAt = startedAt;
            ProcessHandle = processHandle;
            _ownedProcessHandle = processHandle;
        }

        public string TaskId { get; }
        public string TaskDir { get; }
        public string Mode { get; }
        public string Region { get; }
        public DateTimeOffset StartedAt { get; }
        public ICaptureProcessHandle ProcessHandle { get; }
        public CancellationTokenSource LeaseCts { get; } = new();
        public CancellationTokenSource PollCts { get; } = new();
        public TaskCompletionSource<bool> TerminalTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task LeaseTask { get; set; } = Task.CompletedTask;
        public Task MonitorTask { get; set; } = Task.CompletedTask;
        public bool StopRequested => Volatile.Read(ref _stopRequested) != 0;

        public void MarkStopRequested() => Volatile.Write(ref _stopRequested, 1);

        public bool TryClaimCleanup(int owner)
        {
            return Interlocked.CompareExchange(ref _cleanupOwner, owner, 0) == 0;
        }

        public void CancelLeaseSafe()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                LeaseCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void CancelPollSafe()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            try
            {
                PollCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public ICaptureProcessHandle? DetachProcessHandle()
        {
            return Interlocked.Exchange(ref _ownedProcessHandle, null);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            LeaseCts.Dispose();
            PollCts.Dispose();
            Interlocked.Exchange(ref _ownedProcessHandle, null)?.Dispose();
        }
    }
}

internal static class CaptureErrors
{
    public static CaptureErrorMessage FromException(
        Exception exception,
        string fallbackPhase,
        string requestId = "",
        string? taskId = null)
    {
        var failure = exception as CaptureFailureException;
        var phase = failure?.Phase ?? fallbackPhase;
        var code = failure?.Code ?? exception switch
        {
            HttpRequestException => phase == "manifest" ? "capture_manifest_unreachable" : "capture_download_failed",
            UnauthorizedAccessException => "capture_install_access_denied",
            InvalidDataException => phase == "manifest" ? "capture_manifest_invalid" : "capture_package_corrupt",
            IOException => "capture_install_failed",
            Win32Exception win32 when win32.NativeErrorCode == 1223 => "uac_rejected",
            Win32Exception win32 when win32.NativeErrorCode is 225 or 5 or 1260 => "capture_engine_blocked_by_av",
            _ => $"capture_{phase}_failed",
        };

        var diagnosticId = HelperLog.RecordException(code, phase, exception);
        var retryable = failure?.Retryable ?? code is not ("unsupported_os" or "unsupported_arch" or "helper_update_required");
        var actions = new List<HelperErrorAction>();
        if (retryable)
        {
            actions.Add(new HelperErrorAction { Kind = "retry", Label = "다시 시도" });
        }

        if (code is "capture_engine_blocked_by_av" or "capture_engine_stopping" or "uac_rejected" or "capture_datamine_corrupt")
        {
            actions.Add(new HelperErrorAction { Kind = "switch_to_ocr", Label = "화면 스캔(OCR)으로 전환" });
        }

        if (code is "capture_package_corrupt" or "capture_datamine_corrupt" or "capture_install_failed" or "capture_install_access_denied" or "capture_not_installed")
        {
            actions.Add(new HelperErrorAction { Kind = "repair_capture", Label = "다시 내려받아 복구" });
        }

        actions.Add(new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" });
        actions.Add(new HelperErrorAction { Kind = "copy_diagnostics", Label = "진단 정보 복사" });

        var details = failure is not null
            ? new Dictionary<string, string>(failure.Details, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(requestId))
        {
            details["requestId"] = requestId;
        }

        if (!string.IsNullOrWhiteSpace(taskId))
        {
            details["taskId"] = taskId;
        }

        return new CaptureErrorMessage
        {
            RequestId = requestId,
            TaskId = taskId,
            Code = code,
            Phase = phase,
            Title = failure?.Title ?? DefaultTitle(code),
            Message = failure?.Message ?? exception.Message,
            Remedy = failure?.Remedy ?? DefaultRemedy(code),
            Retryable = retryable,
            Actions = actions,
            DiagnosticId = diagnosticId,
            Details = details,
        };
    }

    private static string DefaultTitle(string code) => code switch
    {
        "uac_rejected" => "관리자 권한 승인을 취소했습니다",
        "unsupported_os" => "현재 Windows 버전은 기본 패킷 캡처를 지원하지 않습니다",
        "unsupported_arch" => "현재 시스템 아키텍처는 기본 패킷 캡처를 지원하지 않습니다",
        "scanner_busy" => "OCR 스캔이 진행 중입니다",
        "capture_busy" => "이미 패킷 캡처 작업이 실행 중입니다",
        "capture_engine_stopping" => "이전 패킷 캡처 엔진이 종료되는 중입니다",
        "capture_engine_blocked_by_av" => "보안 소프트웨어가 패킷 캡처 프로그램을 막았을 수 있습니다",
        "capture_manifest_unreachable" => "패킷 캡처 엔진 버전 정보를 가져올 수 없습니다",
        "capture_manifest_invalid" => "패킷 캡처 엔진 버전 정보가 올바르지 않습니다",
        "capture_download_failed" => "패킷 캡처 엔진 다운로드 실패",
        "capture_package_corrupt" => "패킷 캡처 엔진 설치 파일 검증 실패",
        _ => "패킷 캡처 엔진 실행 실패",
    };

    private static string DefaultRemedy(string code) => code switch
    {
        "uac_rejected" => "패킷 캡처 모드는 기본 pktmon을 켜기 위해 Windows 관리자 권한이 필요합니다. 패킷 캡처를 다시 시작하고 UAC 창에서 ‘예’를 누르세요. 화면 스캔(OCR)으로 바꿔도 됩니다.",
        "unsupported_os" or "unsupported_arch" => "화면 스캔(OCR)을 사용하세요.",
        "scanner_busy" => "먼저 OCR 스캔을 중지하거나 끝날 때까지 기다린 뒤 패킷 캡처를 시작하세요.",
        "capture_busy" => "현재 패킷 캡처 작업이 끝날 때까지 기다리거나 먼저 중지하세요.",
        "capture_engine_stopping" => "몇 초 뒤 다시 시도하세요. 오래 걸리면 이 Helper를 다시 시작하거나 화면 스캔(OCR)으로 바꾸세요.",
        "capture_engine_blocked_by_av" => "보안 소프트웨어의 차단 기록을 확인하고 캡처 엔진을 허용 목록에 넣은 뒤 다시 시도하거나 화면 스캔(OCR)으로 바꾸세요.",
        _ => "다시 시도하세요. 문제가 계속되면 로그를 열고 진단 번호를 제공하세요.",
    };
}

internal sealed class WindowsCaptureProcessLauncher : ICaptureProcessLauncher
{
    public ICaptureProcessHandle Start(CaptureProcessLaunchRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            Arguments = request.Arguments,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        var process = Process.Start(startInfo);
        return new WindowsCaptureProcessHandle(process);
    }
}

internal sealed class WindowsCaptureProcessHandle : ICaptureProcessHandle
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _disposeCts = new();
    private Process? _process;
    private Task<bool>? _sharedExitWaitTask;
    private bool _exitWaitFinished;
    private bool _disposeCtsDisposed;
    private bool _disposed;

    public WindowsCaptureProcessHandle(Process? process)
    {
        _process = process;
    }

    public int? ProcessId
    {
        get
        {
            lock (_gate)
            {
                if (_disposed || _process is null)
                {
                    return null;
                }

                try
                {
                    return _process.Id;
                }
                catch
                {
                    return null;
                }
            }
        }
    }

    public bool TryGetHasExited(out bool hasExited)
    {
        lock (_gate)
        {
            if (_disposed || _process is null)
            {
                hasExited = false;
                return false;
            }

            try
            {
                hasExited = _process.HasExited;
                return true;
            }
            catch
            {
                hasExited = false;
                return false;
            }
        }
    }

    public bool TryGetExitCode(out int exitCode)
    {
        lock (_gate)
        {
            if (_disposed || _process is null)
            {
                exitCode = -1;
                return false;
            }

            try
            {
                if (_process.HasExited)
                {
                    exitCode = _process.ExitCode;
                    return true;
                }

                exitCode = -1;
                return false;
            }
            catch
            {
                exitCode = -1;
                return false;
            }
        }
    }

    public async Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken token)
    {
        Task<bool>? exitTask;
        lock (_gate)
        {
            if (_disposed || _process is null)
            {
                return false;
            }

            try
            {
                if (_process.HasExited)
                {
                    return true;
                }
            }
            catch (Win32Exception)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }

            _sharedExitWaitTask ??= CreateSharedExitWaitTaskLocked(_process);
            exitTask = _sharedExitWaitTask;
        }

        if (exitTask.IsCompleted)
        {
            return await exitTask;
        }

        using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        var delayTask = Task.Delay(timeout, delayCts.Token);
        var winner = await Task.WhenAny(exitTask, delayTask);
        if (winner == exitTask)
        {
            delayCts.Cancel();
            return await exitTask;
        }

        token.ThrowIfCancellationRequested();
        return false;
    }

    private Task<bool> CreateSharedExitWaitTaskLocked(Process process)
    {
        var disposeToken = _disposeCts.Token;
        return Task.Run(async () =>
        {
            try
            {
                await process.WaitForExitAsync(disposeToken);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Win32Exception)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
            finally
            {
                DisposeProcessIfMarked();
            }
        }, CancellationToken.None);
    }

    private void DisposeProcessIfMarked()
    {
        Process? toDispose = null;
        var shouldDisposeCts = false;
        lock (_gate)
        {
            _exitWaitFinished = true;
            if (_disposed)
            {
                if (_process is not null)
                {
                    toDispose = _process;
                    _process = null;
                }

                if (!_disposeCtsDisposed)
                {
                    _disposeCtsDisposed = true;
                    shouldDisposeCts = true;
                }
            }
        }

        if (toDispose is not null)
        {
            try
            {
                toDispose.Dispose();
            }
            catch
            {
            }
        }

        if (shouldDisposeCts)
        {
            try
            {
                _disposeCts.Dispose();
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        Process? toDisposeNow = null;
        var canDisposeCtsNow = false;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_sharedExitWaitTask is null || _exitWaitFinished)
            {
                toDisposeNow = _process;
                _process = null;
                if (!_disposeCtsDisposed)
                {
                    _disposeCtsDisposed = true;
                    canDisposeCtsNow = true;
                }
            }
        }

        try
        {
            _disposeCts.Cancel();
        }
        catch
        {
        }

        if (toDisposeNow is not null)
        {
            try
            {
                toDisposeNow.Dispose();
            }
            catch
            {
            }
        }

        if (canDisposeCtsNow)
        {
            try
            {
                _disposeCts.Dispose();
            }
            catch
            {
            }
        }
    }
}
