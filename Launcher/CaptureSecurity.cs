using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Diskiscanner.Helper;

internal static class CaptureSecurity
{
    public const int SupportedManifestSchemaVersion = 1;
    public const int SupportedEngineProtocolVersion = 1;
    public const int MinSupportedWindowsBuild = 19041;
    public const long MaxSnapshotBytes = 32L * 1024 * 1024;
    public const string SnapshotFileName = "snapshot.json";
    public const string InstallReceiptFileName = ".install-receipt.json";
    public const string DatamineFileName = "datamine.json";
    public const string NapFileName = "nap.json";
    public const int MaxConfiguredPorts = 8;
    public const string UnsupportedWindowsBuildReason =
        "현재 Windows 버전이 10 (2004 / Build 19041)보다 낮아 기본 pktmon 캡처를 지원하지 않습니다. 화면 스캔(OCR)을 사용하세요.";

    public static CaptureSystemInfo GetCurrentSystemInfo()
    {
        return new CaptureSystemInfo(
            OperatingSystem.IsWindows(),
            Environment.OSVersion.Version.Build,
            RuntimeInformation.OSArchitecture,
            RuntimeInformation.ProcessArchitecture);
    }

    public static CaptureSystemSupportResult EvaluateSystemSupport(
        CaptureSystemInfo system,
        CaptureSupport? manifestSupport = null)
    {
        if (!system.IsWindows)
        {
            return new CaptureSystemSupportResult(
                Supported: false,
                UnsupportedCode: "unsupported_os",
                UnsupportedReason: "기본 pktmon 캡처는 Windows 10 (2004 / Build 19041) 이상에서만 지원합니다. 화면 스캔(OCR)을 사용하세요.");
        }

        var requiredBuild = Math.Max(MinSupportedWindowsBuild, manifestSupport?.MinWindowsBuild ?? MinSupportedWindowsBuild);
        if (system.WindowsBuild < requiredBuild)
        {
            var reason = requiredBuild == MinSupportedWindowsBuild
                ? UnsupportedWindowsBuildReason
                : $"현재 Windows 버전 Build {system.WindowsBuild}가 캡처 엔진이 요구하는 Build {requiredBuild}보다 낮아 기본 pktmon 캡처를 지원하지 않습니다. 화면 스캔(OCR)을 사용하세요.";
            return new CaptureSystemSupportResult(
                Supported: false,
                UnsupportedCode: "unsupported_os",
                UnsupportedReason: reason);
        }

        if (system.OsArchitecture != Architecture.X64 || system.ProcessArchitecture != Architecture.X64)
        {
            return new CaptureSystemSupportResult(
                Supported: false,
                UnsupportedCode: "unsupported_arch",
                UnsupportedReason: "현재 시스템 아키텍처는 지원하지 않습니다. 기본 pktmon 캡처는 Windows x64에서만 지원합니다. 화면 스캔(OCR)을 사용하세요.");
        }

        return new CaptureSystemSupportResult(Supported: true, UnsupportedCode: null, UnsupportedReason: null);
    }

    public static void ValidateManifest(CaptureManifest manifest, Uri manifestUri, Version helperVersion)
    {
        HelperSecurity.EnsureTrustedDownloadUri(manifestUri, "capture manifest");

        if (manifest.SchemaVersion != SupportedManifestSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported capture manifest schema {manifest.SchemaVersion}; expected {SupportedManifestSchemaVersion}.");
        }

        if (!CaptureManifestStatuses.IsValid(manifest.Status))
        {
            throw new InvalidDataException(
                $"Capture manifest status is invalid: {manifest.Status}. Expected ready, updating, or disabled.");
        }

        if (!Version.TryParse(manifest.LauncherMinVersion, out var minimumHelperVersion))
        {
            throw new InvalidDataException("Capture manifest launcherMinVersion is invalid.");
        }

        if (helperVersion < minimumHelperVersion)
        {
            throw new InvalidOperationException(
                $"Capture manifest requires helper {minimumHelperVersion} or newer; current helper is {helperVersion}.");
        }

        if (manifest.Status == CaptureManifestStatuses.Ready)
        {
            if (!HelperSecurity.IsSafeVersionSegment(manifest.EngineVersion))
            {
                throw new InvalidDataException("Capture manifest engineVersion is invalid.");
            }
        }
        else if (!string.IsNullOrEmpty(manifest.EngineVersion) && !HelperSecurity.IsSafeVersionSegment(manifest.EngineVersion))
        {
            throw new InvalidDataException("Capture manifest engineVersion is invalid.");
        }

        if (manifest.Support is null
            || !manifest.Support.Os.Equals("windows", StringComparison.OrdinalIgnoreCase)
            || manifest.Support.MinWindowsBuild < MinSupportedWindowsBuild
            || !manifest.Support.Architectures.Contains("x64", StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Capture manifest support must declare Windows build {MinSupportedWindowsBuild}+ and x64.");
        }

        if (manifest.Status == CaptureManifestStatuses.Ready)
        {
            if (manifest.Package is null)
            {
                throw new InvalidDataException("Capture manifest with status ready must declare a package.");
            }

            ValidatePackage(manifest.Package, manifestUri);
        }
        else if (manifest.Package is not null)
        {
            ValidatePackage(manifest.Package, manifestUri);
        }

        if (manifest.Datamine is not null)
        {
            ValidateDatamine(manifest.Datamine, manifestUri);
        }

        if (manifest.Nap is not null)
        {
            ValidateProtocolData(manifest.Nap, manifestUri, "nap");
        }

        if (manifest.Ports is not null)
        {
            ValidatePorts(manifest.Ports);
        }
    }

    public static void ValidatePackage(CapturePackage package, Uri manifestUri)
    {
        if (!HelperSecurity.IsSafePackageId(package.Id))
        {
            throw new InvalidDataException($"Capture package id is invalid: {package.Id}.");
        }

        if (!HelperSecurity.IsSafeEntryName(package.Entry))
        {
            throw new InvalidDataException("Capture package entry must be a single .exe filename without path separators.");
        }

        if (package.Size <= 0 || package.ExpandedSize < package.Size)
        {
            throw new InvalidDataException(
                "Capture package size and expandedSize must be positive and expandedSize must not be smaller than size.");
        }

        if (!HelperSecurity.IsSha256(package.Sha256))
        {
            throw new InvalidDataException("Capture package sha256 must be a 64-character hexadecimal digest.");
        }

        if (package.PackageUrls.Count == 0)
        {
            throw new InvalidDataException("Capture package does not contain a package URL.");
        }

        foreach (var rawUrl in package.PackageUrls)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)
                || !Uri.TryCreate(manifestUri, rawUrl.Trim(), out var resolved))
            {
                throw new InvalidDataException($"Capture package URL is invalid: {rawUrl}");
            }

            HelperSecurity.EnsureTrustedDownloadUri(resolved, "capture package");
        }
    }

    public static void ValidateDatamine(CaptureDatamine datamine, Uri manifestUri)
    {
        ValidateProtocolData(datamine, manifestUri, "datamine");
    }

    public static void ValidateProtocolData(CaptureDatamine artifact, Uri manifestUri, string label)
    {
        if (!IsSafeDatamineVersion(artifact.Version))
        {
            throw new InvalidDataException($"Capture {label} version is invalid: {artifact.Version}.");
        }

        if (artifact.Size <= 0)
        {
            throw new InvalidDataException($"Capture {label} size must be positive.");
        }

        if (!HelperSecurity.IsSha256(artifact.Sha256))
        {
            throw new InvalidDataException($"Capture {label} sha256 must be a 64-character hexadecimal digest.");
        }

        if (artifact.Urls.Count == 0)
        {
            throw new InvalidDataException($"Capture {label} does not contain a URL.");
        }

        foreach (var rawUrl in artifact.Urls)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)
                || !Uri.TryCreate(manifestUri, rawUrl.Trim(), out var resolved))
            {
                throw new InvalidDataException($"Capture {label} URL is invalid: {rawUrl}");
            }

            HelperSecurity.EnsureTrustedDownloadUri(resolved, $"capture {label}");
        }
    }

    public static void ValidatePorts(IReadOnlyList<int> ports)
    {
        if (ports.Count == 0 || ports.Count > MaxConfiguredPorts)
        {
            throw new InvalidDataException($"Capture manifest ports must contain between 1 and {MaxConfiguredPorts} UDP port entries.");
        }

        foreach (var port in ports)
        {
            if (port is < 1 or > 65535)
            {
                throw new InvalidDataException($"Capture manifest port is out of valid UDP range (1..65535): {port}.");
            }
        }
    }

    public static bool IsSafeDatamineVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > 64
            || value is "." or ".."
            || value.Contains("..", StringComparison.Ordinal)
            || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || value.Contains(Path.DirectorySeparatorChar)
            || value.Contains(Path.AltDirectorySeparatorChar))
        {
            return false;
        }

        return value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_');
    }

    public static bool IsSafeTaskId(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Length <= 64
            && value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');
    }

    public static string BuildEngineArguments(
        string taskDir,
        string taskId,
        string region,
        string mode,
        string? dataminePath,
        string? napPath = null,
        IReadOnlyList<int>? ports = null)
    {
        if (!IsSafeTaskId(taskId))
        {
            throw new InvalidDataException($"Capture task id is invalid: {taskId}.");
        }

        if (!CaptureRegions.TryNormalize(region, out var normalizedRegion))
        {
            throw new InvalidDataException($"Capture region is invalid: {region}.");
        }

        if (!CaptureModes.TryNormalize(mode, out var normalizedMode))
        {
            throw new InvalidDataException($"Capture mode is invalid: {mode}.");
        }

        var escapedTaskDir = EscapeArgumentValue(Path.GetFullPath(taskDir));
        var arguments = $"bridge --task-dir \"{escapedTaskDir}\" --task-id {taskId} --region {normalizedRegion} --mode {normalizedMode}";
        if (!string.IsNullOrWhiteSpace(dataminePath))
        {
            var escapedDatamine = EscapeArgumentValue(Path.GetFullPath(dataminePath));
            arguments += $" --datamine \"{escapedDatamine}\"";
        }

        if (!string.IsNullOrWhiteSpace(napPath))
        {
            var escapedNap = EscapeArgumentValue(Path.GetFullPath(napPath));
            arguments += $" --nap \"{escapedNap}\"";
        }

        if (ports is { Count: > 0 })
        {
            ValidatePorts(ports);
            var distinctPorts = ports.Distinct().ToList();
            arguments += $" --ports {string.Join(",", distinctPorts)}";
        }

        return arguments;
    }

    public static async Task<List<CaptureInstalledFile>> ExtractZipSafeAsync(
        string packagePath,
        string destination,
        string expectedEntry,
        long declaredExpandedSize,
        CancellationToken token)
    {
        if (!HelperSecurity.IsSafeEntryName(expectedEntry))
        {
            throw new InvalidDataException("Capture package entry must be a single .exe filename.");
        }

        var rootFull = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var maxExpandedBytes = Math.Max(checked(Math.Max(declaredExpandedSize, 0L) * 2L), 512L * 1024 * 1024);

        using var archive = ZipFile.OpenRead(packagePath);
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validatedEntries = new List<(ZipArchiveEntry Entry, string RelativePath, string TargetPath, bool IsDirectory)>();

        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(entry.FullName))
            {
                throw new InvalidDataException("Capture package contains an empty archive entry.");
            }

            if (entry.FullName.Contains(':')
                || entry.FullName.StartsWith('/')
                || entry.FullName.StartsWith('\\')
                || Path.IsPathRooted(entry.FullName))
            {
                throw new InvalidDataException($"Capture package entry escapes target directory: {entry.FullName}");
            }

            var rawSegments = entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (rawSegments.Any(segment => segment is "." or ".."))
            {
                throw new InvalidDataException($"Capture package entry contains traversal segment: {entry.FullName}");
            }

            var targetPath = HelperSecurity.ResolvePathWithinRoot(rootFull, entry.FullName);
            var isDirectory = string.IsNullOrEmpty(entry.Name)
                || entry.FullName.EndsWith('/')
                || entry.FullName.EndsWith('\\');
            var relativePath = HelperSecurity.NormalizeRelativePath(entry.FullName).TrimEnd('/');
            if (!isDirectory)
            {
                if (relativePath.Equals(InstallReceiptFileName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Capture package contains reserved filename: {relativePath}");
                }

                if (!seenFiles.Add(relativePath))
                {
                    throw new InvalidDataException($"Capture package contains duplicate file path: {entry.FullName}");
                }
            }

            validatedEntries.Add((entry, relativePath, targetPath, isDirectory));
        }

        var normalizedExpectedEntry = HelperSecurity.NormalizeRelativePath(expectedEntry);
        if (!seenFiles.Contains(normalizedExpectedEntry))
        {
            throw new InvalidDataException($"Capture package does not contain declared entry: {expectedEntry}");
        }

        var extractedFiles = new List<CaptureInstalledFile>();
        long totalExtracted = 0;
        var buffer = new byte[128 * 1024];

        foreach (var (entry, relativePath, targetPath, isDirectory) in validatedEntries)
        {
            token.ThrowIfCancellationRequested();
            if (isDirectory)
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long entryBytes = 0;

            await using (var input = entry.Open())
            await using (var output = new FileStream(
                targetPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 128 * 1024,
                useAsync: true))
            {
                while (true)
                {
                    var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
                    if (read <= 0)
                    {
                        break;
                    }

                    entryBytes = checked(entryBytes + read);
                    totalExtracted = checked(totalExtracted + read);
                    if (totalExtracted > maxExpandedBytes)
                    {
                        throw new InvalidDataException("Capture package expanded size exceeds safety limit.");
                    }

                    hasher.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                }

                await output.FlushAsync(token);
            }

            extractedFiles.Add(new CaptureInstalledFile
            {
                Path = relativePath,
                Size = entryBytes,
                Sha256 = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant(),
            });
        }

        return extractedFiles;
    }

    public static async Task<CaptureInstallReceipt> VerifyInstalledEngineAsync(
        string installDir,
        CapturePackage expectedPackage,
        string expectedEngineVersion,
        CancellationToken token)
    {
        if (!Directory.Exists(installDir))
        {
            throw new InvalidDataException("Capture engine directory does not exist.");
        }

        var receiptPath = HelperSecurity.ResolvePathWithinRoot(installDir, InstallReceiptFileName);
        if (!File.Exists(receiptPath))
        {
            throw new InvalidDataException("Capture engine install receipt is missing.");
        }

        var receiptJson = await File.ReadAllTextAsync(receiptPath, token);
        var receipt = JsonSerializer.Deserialize(receiptJson, CaptureJsonContext.Default.CaptureInstallReceipt)
            ?? throw new InvalidDataException("Capture engine install receipt is invalid.");

        if (!string.Equals(receipt.EngineVersion, expectedEngineVersion, StringComparison.Ordinal)
            || !string.Equals(receipt.PackageId, expectedPackage.Id, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(receipt.PackageSha256, expectedPackage.Sha256, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(receipt.Entry, expectedPackage.Entry, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Capture engine install receipt does not match manifest metadata.");
        }

        if (receipt.Files.Count == 0)
        {
            throw new InvalidDataException("Capture engine install receipt contains no file entries.");
        }

        var expectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in receipt.Files)
        {
            token.ThrowIfCancellationRequested();
            var normalized = HelperSecurity.NormalizeRelativePath(file.Path);
            if (!expectedPaths.Add(normalized))
            {
                throw new InvalidDataException($"Capture engine receipt contains duplicate file: {file.Path}");
            }

            if (file.Size < 0 || !HelperSecurity.IsSha256(file.Sha256))
            {
                throw new InvalidDataException($"Capture engine receipt metadata is invalid: {file.Path}");
            }

            var fullPath = HelperSecurity.ResolvePathWithinRoot(installDir, normalized);
            if (!File.Exists(fullPath))
            {
                throw new InvalidDataException($"Capture engine file is missing: {normalized}");
            }

            if (new FileInfo(fullPath).Length != file.Size)
            {
                throw new InvalidDataException($"Capture engine file size mismatch: {normalized}");
            }

            await VerifyFileSha256Async(fullPath, file.Sha256, $"Capture engine file checksum mismatch: {normalized}", token);
        }

        var normalizedEntry = HelperSecurity.NormalizeRelativePath(expectedPackage.Entry);
        if (!expectedPaths.Contains(normalizedEntry))
        {
            throw new InvalidDataException($"Capture engine receipt does not declare entry: {expectedPackage.Entry}");
        }

        foreach (var existingFile in Directory.EnumerateFiles(installDir, "*", SearchOption.AllDirectories))
        {
            token.ThrowIfCancellationRequested();
            var relative = HelperSecurity.NormalizeRelativePath(Path.GetRelativePath(installDir, existingFile));
            if (!expectedPaths.Contains(relative)
                && !relative.Equals(InstallReceiptFileName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Capture engine directory contains unexpected file: {relative}");
            }
        }

        return receipt;
    }

    public static async Task VerifyInstalledDatamineAsync(
        string dataminePath,
        CaptureDatamine expectedDatamine,
        CancellationToken token)
    {
        if (!File.Exists(dataminePath))
        {
            throw new InvalidDataException("Capture datamine file is missing.");
        }

        if (new FileInfo(dataminePath).Length != expectedDatamine.Size)
        {
            throw new InvalidDataException("Capture datamine size mismatch.");
        }

        await VerifyFileSha256Async(dataminePath, expectedDatamine.Sha256, "Capture datamine checksum mismatch.", token);
        var bytes = await File.ReadAllBytesAsync(dataminePath, token);
        using var _ = JsonDocument.Parse(bytes);
    }

    public static async Task VerifyInstalledNapAsync(
        string napPath,
        CaptureDatamine expectedNap,
        CancellationToken token)
    {
        if (!File.Exists(napPath))
        {
            throw new InvalidDataException("Capture nap file is missing.");
        }

        if (new FileInfo(napPath).Length != expectedNap.Size)
        {
            throw new InvalidDataException("Capture nap size mismatch.");
        }

        await VerifyFileSha256Async(napPath, expectedNap.Sha256, "Capture nap checksum mismatch.", token);
        var bytes = await File.ReadAllBytesAsync(napPath, token);
        using var doc = JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            throw new InvalidDataException("Capture nap file must be a non-empty JSON array.");
        }
    }

    public static async Task<VerifiedCaptureSnapshot> ReadAndVerifySnapshotAsync(
        string taskDir,
        string? snapshotFile,
        string? expectedSha256,
        CancellationToken token)
    {
        if (!string.Equals(snapshotFile, SnapshotFileName, StringComparison.Ordinal))
        {
            throw new CaptureFailureException(
                "snapshot_file_invalid",
                "snapshot",
                "캡처 스냅샷 파일 이름이 올바르지 않습니다",
                $"캡처 엔진이 잘못된 스냅샷 파일 이름을 선언했습니다: {snapshotFile ?? "(비어 있음)"}.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 다시 시도하거나 캡처 엔진을 업데이트하세요.",
                retryable: true);
        }

        if (string.IsNullOrWhiteSpace(expectedSha256) || !HelperSecurity.IsSha256(expectedSha256))
        {
            throw new CaptureFailureException(
                "snapshot_sha256_mismatch",
                "snapshot",
                "캡처 스냅샷 검증 요약이 올바르지 않습니다",
                "캡처 상태 파일에 올바른 SHA-256 검증 값이 없습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처를 다시 시도하세요.",
                retryable: true);
        }

        string snapshotPath;
        try
        {
            snapshotPath = HelperSecurity.ResolvePathWithinRoot(taskDir, SnapshotFileName);
        }
        catch (Exception ex)
        {
            throw new CaptureFailureException(
                "snapshot_file_invalid",
                "snapshot",
                "캡처 스냅샷 경로가 허용 범위를 벗어났습니다",
                "캡처 스냅샷 경로가 작업 폴더 밖에 있어 차단했습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다.",
                retryable: true,
                innerException: ex);
        }

        if (!File.Exists(snapshotPath))
        {
            throw new CaptureFailureException(
                "snapshot_missing",
                "snapshot",
                "캡처 스냅샷 파일이 없습니다",
                "캡처 엔진은 스냅샷이 준비됐다고 했지만 작업 폴더에서 snapshot.json을 찾지 못했습니다.",
                "캡처를 다시 시작하세요. 계속되면 로그 폴더를 확인하세요.",
                retryable: true);
        }

        var fileInfo = new FileInfo(snapshotPath);
        if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0 || fileInfo.LinkTarget is not null)
        {
            throw new CaptureFailureException(
                "snapshot_file_invalid",
                "snapshot",
                "캡처 스냅샷 경로가 안전하지 않습니다",
                "캡처 스냅샷 파일이 기호 링크나 재분석 지점이라 차단했습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다.",
                retryable: false);
        }

        if (fileInfo.Length <= 0)
        {
            throw new CaptureFailureException(
                "snapshot_json_invalid",
                "snapshot",
                "캡처 스냅샷이 비어 있습니다",
                "캡처 엔진이 만든 snapshot.json 파일이 비어 있습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처를 다시 시도하세요.",
                retryable: true);
        }

        if (fileInfo.Length > MaxSnapshotBytes)
        {
            throw new CaptureFailureException(
                "snapshot_too_large",
                "snapshot",
                "캡처 스냅샷이 안전 크기 한도를 넘었습니다",
                $"캡처 스냅샷 크기가 {fileInfo.Length}바이트로 안전 한도 {MaxSnapshotBytes / (1024 * 1024)} MB를 넘었습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처 엔진 버전을 확인하세요.",
                retryable: true,
                new Dictionary<string, string> { ["snapshotBytes"] = fileInfo.Length.ToString() });
        }

        byte[] bytes;
        await using (var stream = new FileStream(
            snapshotPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            useAsync: true))
        await using (var memory = new MemoryStream((int)Math.Min(fileInfo.Length, MaxSnapshotBytes)))
        {
            var buffer = new byte[64 * 1024];
            long totalRead = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token);
                if (read <= 0)
                {
                    break;
                }

                totalRead += read;
                if (totalRead > MaxSnapshotBytes)
                {
                    throw new CaptureFailureException(
                        "snapshot_too_large",
                        "snapshot",
                        "캡처 스냅샷이 안전 크기 한도를 넘었습니다",
                        $"캡처 스냅샷을 읽는 크기가 안전 한도 {MaxSnapshotBytes / (1024 * 1024)} MB를 넘었습니다.",
                        "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다.",
                        retryable: true);
                }

                memory.Write(buffer, 0, read);
            }

            bytes = memory.ToArray();
        }

        if (bytes.Length == 0)
        {
            throw new CaptureFailureException(
                "snapshot_json_invalid",
                "snapshot",
                "캡처 스냅샷이 비어 있습니다",
                "캡처 스냅샷 파일에 유효한 내용이 없습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처를 다시 시도하세요.",
                retryable: true);
        }

        var actualHash = SHA256.HashData(bytes);
        var expectedHash = Convert.FromHexString(expectedSha256);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
        {
            throw new CaptureFailureException(
                "snapshot_sha256_mismatch",
                "snapshot",
                "캡처 스냅샷 무결성 검사 실패",
                "snapshot.json의 SHA-256 해시가 상태 파일의 값과 달라 파일이 손상되었거나 바뀌었을 수 있습니다.",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처를 다시 실행하세요.",
                retryable: true);
        }

        JsonElement snapshotElement;
        try
        {
            using var document = JsonDocument.Parse(bytes);
            snapshotElement = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new CaptureFailureException(
                "snapshot_json_invalid",
                "snapshot",
                "캡처 스냅샷 JSON 분석 실패",
                $"snapshot.json이 올바른 JSON 문서가 아닙니다: {ex.Message}",
                "스냅샷을 불러오지 않았습니다. 로컬 목록은 그대로입니다. 캡처를 다시 실행하세요.",
                retryable: true,
                innerException: ex);
        }

        return new VerifiedCaptureSnapshot(
            snapshotElement,
            Convert.ToHexString(actualHash).ToLowerInvariant(),
            bytes.Length);
    }

    public static async Task VerifyFileSha256Async(
        string path,
        string expectedHex,
        string errorMessage,
        CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        var actualHash = await SHA256.HashDataAsync(stream, token);
        var expectedHash = Convert.FromHexString(expectedHex);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
        {
            throw new InvalidDataException(errorMessage);
        }
    }

    private static string EscapeArgumentValue(string path)
    {
        return path.TrimEnd('\\').Replace("\"", "\\\"");
    }
}

internal sealed record VerifiedCaptureSnapshot(
    JsonElement Snapshot,
    string Sha256,
    long SizeBytes);
