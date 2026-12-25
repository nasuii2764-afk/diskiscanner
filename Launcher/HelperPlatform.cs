using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Diskiscanner.Helper;

internal static class HelperPlatform
{
    private const long DiskSafetyMargin = 100L * 1024 * 1024;

    public static HelperEnvironmentSnapshot Inspect(ScannerManifest manifest)
    {
        var support = manifest.Support ?? new ScannerSupport
        {
            Os = "windows",
            Architectures = ["x64"],
            MinWindowsBuild = 17763
        };
        var snapshot = new HelperEnvironmentSnapshot
        {
            WindowsBuild = Environment.OSVersion.Version.Build,
            OsArchitecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()
        };

        if (!OperatingSystem.IsWindows() || snapshot.WindowsBuild < support.MinWindowsBuild)
        {
            throw new HelperFailureException(
                "unsupported_os",
                "preflight",
                "현재 Windows 버전은 지원하지 않습니다",
                $"스캐너는 Windows 10 1809 (Build {support.MinWindowsBuild}) 이상이 필요합니다. 현재 Build는 {snapshot.WindowsBuild}입니다.",
                "Windows를 업그레이드한 뒤 다시 시도하세요.",
                retryable: false,
                new Dictionary<string, string> { ["windowsBuild"] = snapshot.WindowsBuild.ToString() });
        }

        if (RuntimeInformation.OSArchitecture != Architecture.X64
            || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            throw new HelperFailureException(
                "unsupported_arch",
                "preflight",
                "현재 시스템 아키텍처는 지원하지 않습니다",
                $"이 버전은 Windows x64만 지원합니다. 현재 시스템은 {snapshot.OsArchitecture}, Helper는 {snapshot.ProcessArchitecture}입니다.",
                "x64 Windows 10/11을 사용하세요. ARM64와 x86은 아직 지원하지 않습니다.",
                retryable: false);
        }

        return snapshot;
    }

    public static PackageSelection SelectPackage(ScannerManifest manifest, HelperEnvironmentSnapshot environment)
    {
        if (manifest.SchemaVersion == 1)
        {
            return new PackageSelection(manifest.LegacyPackage(), "legacy-manifest");
        }

        var frameworkPackage = manifest.Packages.Single(package =>
            package.Mode.Equals(ScannerPackageModes.FrameworkDependent, StringComparison.OrdinalIgnoreCase));
        var selfContainedPackage = manifest.Packages.Single(package =>
            package.Mode.Equals(ScannerPackageModes.SelfContained, StringComparison.OrdinalIgnoreCase));
        environment.DesktopRuntimeAvailable = frameworkPackage.Framework is not null
            && HasRequiredFramework(frameworkPackage.Framework);
        return environment.DesktopRuntimeAvailable
            ? new PackageSelection(frameworkPackage, "desktop-runtime-available")
            : new PackageSelection(selfContainedPackage, "desktop-runtime-missing");
    }

    internal static ScannerPackage SelectPackageForTesting(ScannerManifest manifest, bool desktopRuntimeAvailable)
    {
        if (manifest.SchemaVersion == 1)
        {
            return manifest.LegacyPackage();
        }

        var mode = desktopRuntimeAvailable
            ? ScannerPackageModes.FrameworkDependent
            : ScannerPackageModes.SelfContained;
        return manifest.Packages.Single(package => package.Mode.Equals(mode, StringComparison.OrdinalIgnoreCase));
    }

    public static void EnsureWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HelperFailureException(
                "cache_unwritable",
                "preflight",
                "스캐너 폴더에 쓸 수 없습니다",
                $"Helper가 실행 폴더에 쓸 수 없습니다: {directory}",
                "디스크 권한, 보안 소프트웨어 차단, 제어된 폴더 액세스 설정을 확인하세요.",
                retryable: true,
                new Dictionary<string, string> { ["directory"] = directory },
                ex);
        }
    }

    public static void EnsureDiskSpace(ScannerPackage package, string directory)
    {
        var required = checked(package.Size + package.ExpandedSize + DiskSafetyMargin);
        var root = Path.GetPathRoot(Path.GetFullPath(directory))
            ?? throw new InvalidOperationException("Cannot resolve scanner cache drive.");
        var available = new DriveInfo(root).AvailableFreeSpace;
        if (available < required)
        {
            throw new HelperFailureException(
                "disk_insufficient",
                "preflight",
                "디스크 공간이 부족합니다",
                $"스캐너를 준비하려면 최소 {FormatBytes(required)}의 여유 공간이 필요하지만 현재 {FormatBytes(available)}뿐입니다.",
                "시스템 드라이브 공간을 확보한 뒤 다시 시도하세요. Helper는 미완성 설치를 남기지 않습니다.",
                retryable: true,
                new Dictionary<string, string>
                {
                    ["requiredBytes"] = required.ToString(),
                    ["availableBytes"] = available.ToString()
                });
        }
    }

    public static bool HasRequiredFramework(ScannerFramework framework)
    {
        if (!Version.TryParse(framework.MinVersion, out var minimum))
        {
            return false;
        }

        var roots = DotnetRoots().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var root in roots)
        {
            var sharedFramework = Path.Combine(root, "shared", framework.Name);
            if (!Directory.Exists(sharedFramework))
            {
                continue;
            }

            foreach (var directory in Directory.EnumerateDirectories(sharedFramework))
            {
                if (Version.TryParse(Path.GetFileName(directory), out var installed)
                    && installed.Major == framework.Major
                    && installed >= minimum)
                {
                    return true;
                }
            }
        }

        return roots.Any(root => DotnetListRuntimesContains(root, framework, minimum));
    }

    private static IEnumerable<string> DotnetRoots()
    {
        foreach (var variable in new[] { "DOTNET_ROOT_X64", "DOTNET_ROOT" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value))
            {
                yield return value;
            }
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "dotnet");
        }

        string? registered = null;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
            registered = key?.GetValue("InstallLocation") as string;
        }
        catch
        {
        }

        if (!string.IsNullOrWhiteSpace(registered))
        {
            yield return registered;
        }
    }

    private static bool DotnetListRuntimesContains(string root, ScannerFramework framework, Version minimum)
    {
        var executable = Path.Combine(root, "dotnet.exe");
        if (!File.Exists(executable))
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--list-runtimes",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (process is null || !process.WaitForExit(3000))
            {
                try { process?.Kill(entireProcessTree: true); } catch { }
                return false;
            }

            foreach (var line in process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2
                    && parts[0].Equals(framework.Name, StringComparison.OrdinalIgnoreCase)
                    && Version.TryParse(parts[1], out var installed)
                    && installed.Major == framework.Major
                    && installed >= minimum)
                {
                    return true;
                }
            }
        }
        catch
        {
        }

        return false;
    }

    private static string FormatBytes(long value)
    {
        return value >= 1024L * 1024 * 1024
            ? $"{value / (1024d * 1024 * 1024):F1} GB"
            : $"{value / (1024d * 1024):F0} MB";
    }
}

internal sealed class HelperEnvironmentSnapshot
{
    public int WindowsBuild { get; set; }
    public string OsArchitecture { get; set; } = "";
    public string ProcessArchitecture { get; set; } = "";
    public bool DesktopRuntimeAvailable { get; set; }
}

internal sealed record PackageSelection(ScannerPackage Package, string Reason);

internal sealed class HelperFailureException : Exception
{
    public HelperFailureException(
        string code,
        string phase,
        string title,
        string message,
        string remedy,
        bool retryable,
        Dictionary<string, string>? details = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Phase = phase;
        Title = title;
        Remedy = remedy;
        Retryable = retryable;
        Details = details ?? [];
    }

    public string Code { get; }
    public string Phase { get; }
    public string Title { get; }
    public string Remedy { get; }
    public bool Retryable { get; }
    public Dictionary<string, string> Details { get; }
}

internal sealed class HelperErrorMessage
{
    public string Code { get; set; } = "unknown_error";
    public string Phase { get; set; } = "unknown";
    public string Title { get; set; } = "스캐너 오류가 발생했습니다";
    public string Message { get; set; } = "";
    public string Remedy { get; set; } = "다시 시도하세요. 문제가 계속되면 로그를 여세요.";
    public bool Retryable { get; set; }
    public List<HelperErrorAction> Actions { get; set; } = [];
    public string DiagnosticId { get; set; } = "";
    public Dictionary<string, string> Details { get; set; } = [];
}

internal sealed class HelperErrorAction
{
    public string Kind { get; set; } = "";
    public string Label { get; set; } = "";
}

internal static class HelperErrors
{
    public static HelperErrorMessage FromException(Exception exception, string fallbackPhase)
    {
        var failure = exception as HelperFailureException;
        var phase = failure?.Phase ?? fallbackPhase;
        var code = failure?.Code ?? exception switch
        {
            HttpRequestException => phase == "manifest" ? "manifest_unreachable" : "download_failed",
            UnauthorizedAccessException => "install_access_denied",
            InvalidDataException => phase == "manifest" ? "manifest_invalid" : "package_corrupt",
            IOException => "install_failed",
            System.Net.HttpListenerException => "port_in_use",
            Win32Exception win32 when win32.NativeErrorCode == 1223 => "uac_cancelled",
            _ => $"{phase}_failed"
        };
        var diagnosticId = HelperLog.RecordException(code, phase, exception);
        var retryable = failure?.Retryable ?? code is not ("unsupported_os" or "unsupported_arch");
        var actions = new List<HelperErrorAction>();
        if (retryable)
        {
            actions.Add(new HelperErrorAction { Kind = "retry", Label = "다시 시도" });
        }

        if (code is "package_corrupt" or "install_failed" or "install_access_denied")
        {
            actions.Add(new HelperErrorAction { Kind = "repair", Label = "다시 내려받아 복구" });
        }

        actions.Add(new HelperErrorAction { Kind = "open_logs", Label = "로그 폴더 열기" });
        actions.Add(new HelperErrorAction { Kind = "copy_diagnostics", Label = "진단 정보 복사" });
        return new HelperErrorMessage
        {
            Code = code,
            Phase = phase,
            Title = failure?.Title ?? DefaultTitle(code),
            Message = failure?.Message ?? exception.Message,
            Remedy = failure?.Remedy ?? DefaultRemedy(code),
            Retryable = retryable,
            Actions = actions,
            DiagnosticId = diagnosticId,
            Details = failure?.Details ?? []
        };
    }

    private static string DefaultTitle(string code) => code switch
    {
        "manifest_unreachable" => "스캐너 버전 정보를 가져올 수 없습니다",
        "manifest_invalid" => "스캐너 버전 정보가 올바르지 않습니다",
        "download_failed" => "스캐너 다운로드 실패",
        "package_corrupt" => "스캐너 설치 파일 검증 실패",
        "install_access_denied" => "스캐너를 설치할 권한이 없습니다",
        "uac_cancelled" => "관리자 권한 승인을 취소했습니다",
        "native_dependency_missing" => "스캐너 실행 구성 요소가 없습니다",
        "child_exited" => "스캐너가 시작한 뒤 바로 종료되었습니다",
        "child_handshake_timeout" => "스캐너 시작 시간 초과",
        "port_in_use" => "스캔 도우미 포트가 사용 중입니다",
        _ => "OCR 스캐너 준비 실패"
    };

    private static string DefaultRemedy(string code) => code switch
    {
        "manifest_unreachable" or "download_failed" => "네트워크를 확인한 뒤 다시 시도하세요. Helper가 대체 다운로드 주소를 자동으로 시도합니다.",
        "package_corrupt" => "‘다시 내려받아 복구’를 선택하세요. Helper가 손상된 캐시를 지우고 다시 설치합니다.",
        "install_access_denied" => "보안 소프트웨어나 제어된 폴더 액세스 설정을 확인한 뒤 다시 복구하세요.",
        "uac_cancelled" => "권한 상승이 필요한 게임을 스캔하려면 관리자 권한으로 다시 시작하고 UAC를 확인하세요.",
        "native_dependency_missing" => "‘다시 내려받아 복구’를 선택하세요. 필요한 VC 구성 요소는 스캐너 패키지에 포함되어야 합니다.",
        "port_in_use" => "다른 스캔 도우미를 닫고 다시 시작하세요. 그래도 안 되면 컴퓨터를 다시 시작한 뒤 Helper를 실행하세요.",
        _ => "다시 시도하세요. 문제가 계속되면 로그를 열고 진단 번호를 제공하세요."
    };
}

internal static class HelperLog
{
    private static readonly object Sync = new();

    public static string DirectoryPath => Path.Combine(HelperStorageManager.DefaultDataRoot(), "logs");

    public static string RecordException(string code, string phase, Exception exception)
    {
        var id = Convert.ToHexString(Guid.NewGuid().ToByteArray()[..6]).ToLowerInvariant();
        Write($"ERROR id={id} code={code} phase={phase} type={exception.GetType().Name} message={exception.Message}\n{exception}");
        return id;
    }

    public static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(DirectoryPath);
                var path = Path.Combine(DirectoryPath, $"helper-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
                foreach (var stale in new DirectoryInfo(DirectoryPath)
                    .EnumerateFiles("helper-*.log")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Skip(7))
                {
                    try { stale.Delete(); } catch { }
                }
            }
        }
        catch
        {
        }
    }
}
