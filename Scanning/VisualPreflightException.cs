namespace ZZZScannerNext.Scanning;

public sealed class VisualPreflightException : InvalidOperationException, IScannerFailureException
{
    private VisualPreflightException(
        string reason,
        string message,
        IReadOnlyDictionary<string, object?> diagnosticDetails)
        : base(message)
    {
        Reason = reason;
        DiagnosticDetails = diagnosticDetails;
    }

    public string Reason { get; }
    public string Code => Reason switch
    {
        "capture_unavailable" => "capture_failed",
        "inventory_screen_unreadable" => "inventory_screen_unreadable",
        "unsupported_display_layout" => "unsupported_display_layout",
        _ => "inventory_screen_not_detected"
    };
    public string Title => Code switch
    {
        "capture_failed" => "게임 화면을 읽을 수 없습니다",
        "inventory_screen_unreadable" => "드라이브 디스크 창고 화면을 확인할 수 없습니다",
        "unsupported_display_layout" => "현재 표시 배율은 지원하지 않습니다",
        _ => "드라이브 디스크 창고를 찾지 못했습니다"
    };
    public string Remedy => Code switch
    {
        "capture_failed" => "게임을 최소화하지 말고 화면에 보이게 둔 뒤, 가리는 창을 닫고 다시 시도하세요.",
        "inventory_screen_unreadable" => "창고 일부는 감지했지만 제목과 배치를 함께 확인하지 못했습니다. 가리는 것을 닫고 창고 화면이 전체 보이게 한 뒤 다시 시도하세요.",
        "unsupported_display_layout" => "16:9 창 모드(예: 1920×1080 또는 1280×720)로 바꾸고 16:10이나 울트라와이드 비율은 피한 뒤 다시 시도하세요.",
        _ => "게임을 한국어로 설정하고 가방의 드라이브 디스크 화면을 연 뒤 다시 시도하세요."
    };
    public bool Retryable => true;
    public IReadOnlyDictionary<string, object?> DiagnosticDetails { get; }

    internal static VisualPreflightException Create(
        string reason,
        string message,
        ChromaticProbeResult? anchor,
        bool headerDetected,
        int headerScore,
        int gridStructureScore,
        int layoutScore,
        bool inventoryCountDetected,
        int countConsensusFrames,
        int stableFrames,
        int requiredStableFrames,
        GameWindow window,
        string visualProfileId)
    {
        anchor ??= new ChromaticProbeResult(false, 0, 0, 0, 0, 0, 180, 100, 100, System.Drawing.Color.Empty, VisualTransformClass.Unknown, 0, 0);
        return new VisualPreflightException(
            reason,
            message,
            ScanDiagnosticDetails.Preflight(
                reason,
                VisualProbeEvaluator.TransformClassName(anchor.TransformClass),
                anchor.Score,
                gridStructureScore,
                headerDetected,
                headerScore,
                gridStructureScore,
                layoutScore,
                inventoryCountDetected,
                countConsensusFrames,
                anchor.HueDelta,
                anchor.SaturationDeltaPercent,
                anchor.ValueDeltaPercent,
                stableFrames,
                requiredStableFrames,
                window.ClientScreenRect.Width,
                window.ClientScreenRect.Height,
                window.Dpi,
                window.ActiveCaptureMode,
                visualProfileId));
    }
}

internal readonly record struct VisualPreflightResult(
    ChromaticProbeResult Anchor,
    bool HeaderDetected,
    int HeaderScore,
    int GridStructureScore,
    int LayoutScore,
    int? InventoryCount,
    int? InventoryCapacity,
    int CountConsensusFrames,
    WarehouseMonitorPlan MonitorPlan);

public sealed class VisualPreflightGate
{
    private readonly int _requiredStableFrames;

    public VisualPreflightGate(int requiredStableFrames = 2)
    {
        _requiredStableFrames = Math.Max(1, requiredStableFrames);
    }

    public int StableFrames { get; private set; }
    public bool Accepted { get; private set; }

    public bool Observe(bool captureHealthy, bool headerDetected, bool gridPassed, bool layoutPassed)
    {
        if (Accepted)
        {
            return true;
        }

        StableFrames = captureHealthy && headerDetected && (gridPassed || layoutPassed)
            ? StableFrames + 1
            : 0;
        Accepted = StableFrames >= _requiredStableFrames;
        return Accepted;
    }
}

internal sealed class ScanSessionDiagnosticException : InvalidOperationException, IScannerFailureException
{
    public ScanSessionDiagnosticException(
        Exception innerException,
        ScanSessionDiagnostics? diagnostics,
        ScanTerminalSnapshot terminalSnapshot)
        : base(innerException.Message, innerException)
    {
        var scannerFailure = innerException as IScannerFailureException;
        Code = scannerFailure?.Code ?? "scan_failed";
        Title = scannerFailure?.Title ?? "스캔 실패";
        Remedy = scannerFailure?.Remedy ?? "다시 시도하세요. 문제가 계속되면 로그를 확인하세요.";
        Retryable = scannerFailure?.Retryable ?? true;
        var original = ScanDiagnosticDetails.FromException(innerException)
            ?? new Dictionary<string, object?>();
        var session = diagnostics is null
            ? new Dictionary<string, object?>()
            : ScanDiagnosticDetails.Session(diagnostics);
        DiagnosticDetails = ScanDiagnosticDetails.Merge(
            ScanDiagnosticDetails.Merge(original, session),
            ScanDiagnosticDetails.Terminal(terminalSnapshot));
        TerminalSnapshot = terminalSnapshot;
    }

    public ScanTerminalSnapshot TerminalSnapshot { get; }
    public IReadOnlyDictionary<string, object?> DiagnosticDetails { get; }
    public string Code { get; }
    public string Title { get; }
    public string Remedy { get; }
    public bool Retryable { get; }
}
