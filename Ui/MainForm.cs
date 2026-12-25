using System.Diagnostics;
using Diskiscanner.Cleaning;
using Diskiscanner.Interop;
using Diskiscanner.Scanning;

namespace Diskiscanner.Ui;

public sealed class MainForm : Form
{
    private const int StopHotKeyId = 0x5A5A;

    private readonly ScanProfileFile _profiles;
    private readonly ScanController _controller;

    private readonly ComboBox _traversalModeCombo = new();
    private readonly TextBox _processBox = new();
    private readonly NumericUpDown _maxItems = new();
    private readonly CheckBox _onlyLevel15 = new();
    private readonly CheckBox _bringToFront = new();
    private readonly CheckBox _showDebugImages = new();
    private readonly CheckBox _highSpeedOcr = new();
    private readonly CheckBox _ocrShadowDataset = new();
    private readonly CheckBox _fastOcrShadow = new();
    private readonly CheckBox _fastOcrAssist = new();
    private readonly CheckBox _fastMode = new();
    private readonly CheckBox _adaptiveTiming = new();
    private readonly ComboBox _captureModeCombo = new();
    private readonly ComboBox _panelStabilityModeCombo = new();
    private readonly ComboBox _scrollAcceptModeCombo = new();
    private readonly ComboBox _panelAcceptModeCombo = new();
    private readonly ComboBox _postScrollPanelAcceptModeCombo = new();
    private readonly NumericUpDown _panelMinAcceptFloorMs = new();
    private readonly NumericUpDown _ocrWorkers = new();
    private readonly NumericUpDown _ocrBatchSize = new();
    private readonly NumericUpDown _ocrQueueCapacity = new();
    private readonly NumericUpDown _ocrIntraOpThreads = new();
    private readonly Button _startButton = new();
    private readonly Button _stopButton = new();
    private readonly Button _detectButton = new();
    private readonly Button _openOutputButton = new();
    private readonly Button _advancedToggleButton = new();
    private readonly LinkLabel _outputLink = new();
    private readonly Label _statusLabel = new();

    private CancellationTokenSource? _scanCancellation;
    private string? _lastOutputDirectory;
    private GroupBox? _advancedGroup;
    private bool _advancedExpanded;
    private bool _startPromptOpen;

    public MainForm()
    {
        Text = "Diskiscanner";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimumSize = new Size(430, 520);
        ClientSize = FitInitialSize(new Size(430, 560));
        StartPosition = FormStartPosition.CenterScreen;

        _profiles = ScanProfileFile.Load();
        _controller = new ScanController(_profiles, WikiData.Load());

        BuildUi();
        LoadDefaults();
    }

    private void BuildUi()
    {
        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(0)
        };
        Controls.Add(scroll);

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            Padding = new Padding(14),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        scroll.Controls.Add(root);

        var basic = CreateGroup(root, "기본 설정");
        AddLabel(basic, "프로세스 이름");
        ConfigureSingleLine(_processBox);
        basic.Controls.Add(_processBox);

        AddLabel(basic, "읽기 한도(0=제한 없음)");
        _maxItems.Minimum = 0;
        _maxItems.Maximum = 9999;
        ConfigureSingleLine(_maxItems);
        basic.Controls.Add(_maxItems);

        AddLabel(basic, "등급");
        var rarityLabel = new Label
        {
            Text = "S",
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 2)
        };
        basic.Controls.Add(rarityLabel);

        _onlyLevel15.Text = "레벨 15 디스크만 읽기";
        _onlyLevel15.AutoSize = true;
        basic.Controls.Add(_onlyLevel15);

        _bringToFront.Text = "게임 창을 앞으로 가져오기";
        _bringToFront.AutoSize = true;
        basic.Controls.Add(_bringToFront);

        var action = CreateGroup(root, "작업 및 결과물");
        var actionRow = new TableLayoutPanel
        {
            ColumnCount = 3,
            Dock = DockStyle.Top,
            Height = 38,
            Margin = new Padding(0, 2, 0, 8)
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        action.Controls.Add(actionRow);

        _detectButton.Text = "창 확인";
        ConfigureButton(_detectButton);
        _detectButton.Click += (_, _) => DetectWindow();
        actionRow.Controls.Add(_detectButton, 0, 0);

        _startButton.Text = "스캔 시작";
        ConfigureButton(_startButton);
        _startButton.Click += async (_, _) => await StartScanAsync();
        actionRow.Controls.Add(_startButton, 1, 0);

        _stopButton.Text = "중지";
        ConfigureButton(_stopButton);
        _stopButton.Enabled = false;
        _stopButton.Click += (_, _) => _scanCancellation?.Cancel();
        actionRow.Controls.Add(_stopButton, 2, 0);

        _openOutputButton.Text = "결과물 폴더 열기";
        _openOutputButton.Dock = DockStyle.Top;
        _openOutputButton.Height = 34;
        _openOutputButton.Enabled = false;
        _openOutputButton.Margin = new Padding(0, 0, 0, 8);
        _openOutputButton.Click += (_, _) => OpenOutputDirectory();
        action.Controls.Add(_openOutputButton);

        AddLabel(action, "결과물 경로");
        _outputLink.Text = "스캔을 마치면 결과물 폴더가 표시됩니다";
        _outputLink.Dock = DockStyle.Top;
        _outputLink.Height = 42;
        _outputLink.Enabled = false;
        _outputLink.LinkBehavior = LinkBehavior.HoverUnderline;
        _outputLink.TextAlign = ContentAlignment.MiddleLeft;
        _outputLink.LinkClicked += (_, _) => OpenOutputDirectory();
        action.Controls.Add(_outputLink);

        _statusLabel.Text = "준비됨";
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Top;
        _statusLabel.Height = 24;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        action.Controls.Add(_statusLabel);

        _advancedToggleButton.Text = "고급 설정 펼치기";
        _advancedToggleButton.Dock = DockStyle.Top;
        _advancedToggleButton.Height = 34;
        _advancedToggleButton.Margin = new Padding(0, 0, 0, 10);
        _advancedToggleButton.Click += (_, _) => ToggleAdvancedSettings();
        root.Controls.Add(_advancedToggleButton);

        var advanced = CreateGroup(root, "고급 설정", out _advancedGroup);
        _advancedGroup.Visible = false;

        AddLabel(advanced, "스캔 방식");
        _traversalModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_traversalModeCombo);
        advanced.Controls.Add(_traversalModeCombo);

        _highSpeedOcr.Text = "빠른 글자 읽기";
        _highSpeedOcr.AutoSize = true;
        advanced.Controls.Add(_highSpeedOcr);

        _showDebugImages.Text = "진단 이미지 저장";
        _showDebugImages.AutoSize = true;
        advanced.Controls.Add(_showDebugImages);

        _ocrShadowDataset.Text = "학습 데이터 수집";
        _ocrShadowDataset.AutoSize = true;
        advanced.Controls.Add(_ocrShadowDataset);

        _fastOcrShadow.Text = "빠른 경로 비교(진단)";
        _fastOcrShadow.AutoSize = true;
        advanced.Controls.Add(_fastOcrShadow);

        _fastOcrAssist.Text = "빠른 경로 보조";
        _fastOcrAssist.AutoSize = true;
        advanced.Controls.Add(_fastOcrAssist);

        _fastMode.Text = "검증된 빠른 모드";
        _fastMode.AutoSize = true;
        advanced.Controls.Add(_fastMode);

        _adaptiveTiming.Text = "이번 스캔 대기 자동 조절";
        _adaptiveTiming.AutoSize = true;
        advanced.Controls.Add(_adaptiveTiming);

        AddLabel(advanced, "화면 캡처 방식");
        _captureModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_captureModeCombo);
        advanced.Controls.Add(_captureModeCombo);

        AddLabel(advanced, "패널 확인 방식");
        _panelStabilityModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_panelStabilityModeCombo);
        advanced.Controls.Add(_panelStabilityModeCombo);

        AddLabel(advanced, "스크롤 수락 정책");
        _scrollAcceptModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_scrollAcceptModeCombo);
        advanced.Controls.Add(_scrollAcceptModeCombo);

        AddLabel(advanced, "패널 수락 정책");
        _panelAcceptModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_panelAcceptModeCombo);
        advanced.Controls.Add(_panelAcceptModeCombo);

        AddLabel(advanced, "스크롤 후 첫 칸 정책");
        _postScrollPanelAcceptModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        ConfigureSingleLine(_postScrollPanelAcceptModeCombo);
        advanced.Controls.Add(_postScrollPanelAcceptModeCombo);

        var numericGrid = new TableLayoutPanel
        {
            ColumnCount = 2,
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 4, 0, 0)
        };
        numericGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        numericGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        advanced.Controls.Add(numericGrid);

        AddNumericSetting(numericGrid, "OCR 스레드(0=자동)", _ocrWorkers, 0, 4);
        AddNumericSetting(numericGrid, "OCR 배치 크기", _ocrBatchSize, 1, 16);
        AddNumericSetting(numericGrid, "대기열 용량", _ocrQueueCapacity, 1, 256);
        AddNumericSetting(numericGrid, "IntraOp 스레드", _ocrIntraOpThreads, 1, 8);
        AddNumericSetting(numericGrid, "패널 최소 대기(ms)", _panelMinAcceptFloorMs, 90, 120);
    }

    private void LoadDefaults()
    {
        var defaults = new ScanOptions();

        _processBox.Text = defaults.ProcessName;
        _maxItems.Value = defaults.MaxItems;
        _onlyLevel15.Checked = defaults.StopAtNonLevel15;
        _bringToFront.Checked = defaults.BringToFront;
        _highSpeedOcr.Checked = defaults.HighSpeedOcr;
        _showDebugImages.Checked = defaults.ShowDebugImages;
        _ocrShadowDataset.Checked = defaults.OcrShadowDataset;
        _fastOcrShadow.Checked = defaults.FastOcrShadow;
        _fastOcrAssist.Checked = defaults.FastOcrAssist;
        _fastMode.Checked = defaults.FastMode;
        _adaptiveTiming.Checked = defaults.AdaptiveTiming == true;
        _captureModeCombo.Items.AddRange(["GDI", "DXGI"]);
        _captureModeCombo.SelectedIndex = defaults.CaptureMode == CaptureMode.Dxgi ? 1 : 0;
        _panelStabilityModeCombo.Items.AddRange(["패널", "텍스트 핵심", "자동"]);
        _panelStabilityModeCombo.SelectedIndex = 0;
        _scrollAcceptModeCombo.Items.AddRange(["안전", "빠른 한 줄"]);
        _scrollAcceptModeCombo.SelectedIndex = 0;
        _panelAcceptModeCombo.Items.AddRange(["안전", "적응형 빠른 전체 ROI"]);
        _panelAcceptModeCombo.SelectedIndex = 0;
        _postScrollPanelAcceptModeCombo.Items.AddRange(["안전", "스크롤 후 적응형"]);
        _postScrollPanelAcceptModeCombo.SelectedIndex = 0;
        _panelMinAcceptFloorMs.Value = defaults.PanelMinAcceptFloorMs;
        _ocrWorkers.Value = defaults.OcrWorkerCount;
        _ocrBatchSize.Value = defaults.OcrBatchSize;
        _ocrQueueCapacity.Value = defaults.OcrQueueCapacity;
        _ocrIntraOpThreads.Value = defaults.OcrIntraOpThreads;
        _fastMode.CheckedChanged += (_, _) => SyncFastModeDefaults();

        _traversalModeCombo.Items.AddRange([
            "기본(겹침 서명)",
            "겹침 서명 스캔",
            "안전 밴드 스캔",
            "보정 페이지 넘김",
            "구버전 3행"
        ]);
        _traversalModeCombo.SelectedIndex = 0;
        SyncFastModeDefaults();
    }

    private void SyncFastModeDefaults()
    {
        if (_panelStabilityModeCombo.SelectedIndex < 0)
        {
            _panelStabilityModeCombo.SelectedIndex = 0;
        }

        if (!_fastMode.Checked)
        {
            _scrollAcceptModeCombo.SelectedIndex = ScanModeDefaults.ScrollAccept(false) == ScrollAcceptMode.Safe ? 0 : 1;
            _panelAcceptModeCombo.SelectedIndex = ScanModeDefaults.PanelAccept(false) == PanelAcceptMode.Safe ? 0 : 1;
            return;
        }

        _scrollAcceptModeCombo.SelectedIndex = ScanModeDefaults.ScrollAccept(true) == ScrollAcceptMode.EarlyOneRow ? 1 : 0;
        _panelAcceptModeCombo.SelectedIndex = ScanModeDefaults.PanelAccept(true) == PanelAcceptMode.AdaptiveEarlyFullRoi ? 1 : 0;
    }

    private async Task StartScanAsync()
    {
        var options = ReadOptions();
        if (options.Rarities.Count == 0)
        {
            MessageBox.Show("등급을 하나 이상 선택하세요.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_startPromptOpen || _scanCancellation is not null)
        {
            return;
        }

        _startPromptOpen = true;
        try
        {
            var confirmation = MessageBox.Show(
                this,
                "마우스에서 손을 떼주세요.\n\n스캔을 시작하면 게임 창을 클릭하고 마우스 휠을 움직입니다.\n스캔이 끝날 때까지 마우스와 키보드를 조작하지 마세요.\n\n확인을 누르면 3초 후에 스캔을 시작합니다.",
                "스캔 시작",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1);
            if (confirmation != DialogResult.OK)
            {
                _statusLabel.Text = "준비됨";
                return;
            }

            _startButton.Enabled = false;
            for (var seconds = 3; seconds > 0; seconds--)
            {
                _statusLabel.Text = $"마우스에서 손을 떼주세요. {seconds}초 후 스캔을 시작합니다.";
                await Task.Delay(1000);
            }
        }
        finally
        {
            _startPromptOpen = false;
            _startButton.Enabled = _scanCancellation is null;
        }

        SetOutputDirectory(null);
        _statusLabel.Text = "스캔 중";
        _scanCancellation = new CancellationTokenSource();
        SetScanningState(true);

        try
        {
            var progress = new Progress<ScanProgress>(p =>
            {
                if (!string.IsNullOrWhiteSpace(p.Message))
                    _statusLabel.Text = p.Message;
            });
            var result = await Task.Run(
                async () => await _controller.ScanAsync(options, progress, _scanCancellation.Token),
                _scanCancellation.Token);
            SetOutputDirectory(result.OutputDirectory);
            _statusLabel.Text = result.Outcome.Message(result.Items.Count, result.Failed);
            MessageBox.Show(_statusLabel.Text, Text, MessageBoxButtons.OK,
                result.Outcome.TaskComplete ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "중지됨";
        }
        catch (Exception ex)
        {
            if (ex is ScanSessionDiagnosticException session) SetOutputDirectory(session.TerminalSnapshot.OutputDirectory);
            _statusLabel.Text = "스캔 오류";
            MessageBox.Show(ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _scanCancellation?.Dispose();
            _scanCancellation = null;
            SetScanningState(false);
        }
    }

    private ScanOptions ReadOptions()
    {
        var options = new ScanOptions
        {
            ProcessName = _processBox.Text.Trim(),
            ProfileName = _fastMode.Checked ? ResolveProfileName(ScanOptions.FastProfileName) : ResolveProfileName(),
            TraversalMode = SelectedTraversalMode(),
            MaxItems = (int)_maxItems.Value,
            BringToFront = _bringToFront.Checked,
            ShowDebugImages = _showDebugImages.Checked,
            StopAtNonLevel15 = _onlyLevel15.Checked,
            HighSpeedOcr = _highSpeedOcr.Checked,
            OcrShadowDataset = _ocrShadowDataset.Checked,
            FastOcrShadow = _fastOcrShadow.Checked,
            FastOcrAssist = _fastMode.Checked || _fastOcrAssist.Checked,
            FastMode = _fastMode.Checked,
            AdaptiveTiming = _adaptiveTiming.Checked ? true : null,
            CaptureMode = SelectedCaptureMode(),
            PanelStabilityMode = SelectedPanelStabilityMode(),
            ScrollAcceptMode = SelectedScrollAcceptMode(),
            PanelAcceptMode = SelectedPanelAcceptMode(),
            PostScrollPanelAcceptMode = SelectedPostScrollPanelAcceptMode(),
            PanelMinAcceptFloorMs = (int)_panelMinAcceptFloorMs.Value,
            OverlapConflictMode = ScanModeDefaults.OverlapConflict(_fastMode.Checked),
            ProfileRouting = ProfileRoutingMode.Strict,
            VisualProfileClient = VisualProfileClientKind.Auto,
            OcrBatchSize = (int)_ocrBatchSize.Value,
            OcrWorkerCount = (int)_ocrWorkers.Value,
            OcrQueueCapacity = (int)_ocrQueueCapacity.Value,
            OcrIntraOpThreads = (int)_ocrIntraOpThreads.Value
        };
        options.Rarities.Clear();
        options.Rarities.Add("S");
        return options;
    }

    private CaptureMode SelectedCaptureMode() =>
        _captureModeCombo.SelectedIndex == 1 ? CaptureMode.Dxgi : CaptureMode.Gdi;

    private PanelStabilityMode SelectedPanelStabilityMode() =>
        _panelStabilityModeCombo.SelectedIndex switch
        {
            2 => PanelStabilityMode.Auto,
            1 => PanelStabilityMode.TextCore,
            _ => PanelStabilityMode.Panel
        };

    private ScrollAcceptMode SelectedScrollAcceptMode() =>
        _scrollAcceptModeCombo.SelectedIndex == 1 ? ScrollAcceptMode.EarlyOneRow : ScrollAcceptMode.Safe;

    private PanelAcceptMode SelectedPanelAcceptMode() =>
        _panelAcceptModeCombo.SelectedIndex == 1 ? PanelAcceptMode.AdaptiveEarlyFullRoi : PanelAcceptMode.Safe;

    private PostScrollPanelAcceptMode SelectedPostScrollPanelAcceptMode() =>
        _postScrollPanelAcceptModeCombo.SelectedIndex == 1
            ? PostScrollPanelAcceptMode.AdaptiveAfterScroll
            : PostScrollPanelAcceptMode.Safe;

    private string ResolveProfileName(string? requestedProfileName = null)
    {
        var defaultProfileName = ScanOptions.DefaultProfileName;
        if (!string.IsNullOrWhiteSpace(requestedProfileName)
            && _profiles.Find(requestedProfileName) is not null)
        {
            return requestedProfileName;
        }

        if (_profiles.Find(defaultProfileName) is not null)
        {
            return defaultProfileName;
        }

        return _profiles.Profiles.FirstOrDefault()?.Name ?? defaultProfileName;
    }

    private ScanTraversalMode SelectedTraversalMode()
    {
        return _traversalModeCombo.SelectedIndex switch
        {
            1 => ScanTraversalMode.OverlapSignaturePage,
            2 => ScanTraversalMode.SafeBandViewport,
            3 => ScanTraversalMode.CalibratedPage,
            4 => ScanTraversalMode.LegacyThirdRow,
            _ => ScanTraversalMode.FromProfile
        };
    }

    private void DetectWindow()
    {
        try
        {
            using var window = GameWindow.Find(_processBox.Text.Trim());
            if (_bringToFront.Checked)
            {
                window.BringToFront();
            }

            _statusLabel.Text = "창 확인 성공";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "창 확인 실패";
            MessageBox.Show(ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenOutputDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_lastOutputDirectory) && Directory.Exists(_lastOutputDirectory))
        {
            Process.Start(new ProcessStartInfo { FileName = _lastOutputDirectory, UseShellExecute = true });
        }
    }

    private void SetOutputDirectory(string? outputDirectory)
    {
        _lastOutputDirectory = outputDirectory;
        var canOpen = !string.IsNullOrWhiteSpace(outputDirectory) && Directory.Exists(outputDirectory);
        _openOutputButton.Enabled = canOpen;
        _outputLink.Enabled = canOpen;
        _outputLink.Text = canOpen ? outputDirectory! : "스캔을 마치면 결과물 폴더가 표시됩니다";
    }

    private void SetScanningState(bool scanning)
    {
        _startButton.Enabled = !scanning;
        _stopButton.Enabled = scanning;
        _detectButton.Enabled = !scanning;
        _advancedToggleButton.Enabled = !scanning;
    }

    private void ToggleAdvancedSettings()
    {
        _advancedExpanded = !_advancedExpanded;
        if (_advancedGroup is not null)
        {
            _advancedGroup.Visible = _advancedExpanded;
        }

        _advancedToggleButton.Text = _advancedExpanded ? "고급 설정 접기" : "고급 설정 펼치기";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.RegisterHotKey(Handle, StopHotKeyId, NativeMethods.ModControl | NativeMethods.ModShift, NativeMethods.VkC);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        NativeMethods.UnregisterHotKey(Handle, StopHotKeyId);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WmHotKey && m.WParam.ToInt32() == StopHotKeyId)
        {
            _scanCancellation?.Cancel();
            return;
        }

        base.WndProc(ref m);
    }

    private static TableLayoutPanel CreateGroup(Control parent, string title)
    {
        return CreateGroup(parent, title, out _);
    }

    private static TableLayoutPanel CreateGroup(Control parent, string title, out GroupBox group)
    {
        group = new GroupBox
        {
            Text = title,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 0, 10)
        };

        var table = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(0)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        group.Controls.Add(table);
        parent.Controls.Add(group);
        return table;
    }

    private static void AddLabel(Control parent, string text)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            Padding = new Padding(0, 8, 0, 2),
            Margin = new Padding(0)
        });
    }

    private static void AddNumericSetting(TableLayoutPanel parent, string label, NumericUpDown numeric, int minimum, int maximum)
    {
        var panel = new TableLayoutPanel
        {
            RowCount = 2,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 8, 6)
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        panel.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 2),
            Margin = new Padding(0)
        });

        numeric.Minimum = minimum;
        numeric.Maximum = maximum;
        ConfigureSingleLine(numeric);
        panel.Controls.Add(numeric);

        var index = parent.Controls.Count;
        parent.Controls.Add(panel, index % 2, index / 2);
    }

    private static void ConfigureSingleLine(Control control)
    {
        control.Dock = DockStyle.Top;
        control.Margin = new Padding(0, 0, 0, 4);
        control.Height = 26;
    }

    private static void ConfigureButton(Button button)
    {
        button.Dock = DockStyle.Fill;
        button.Height = 34;
        button.Margin = new Padding(2, 0, 2, 0);
    }

    private static Size FitInitialSize(Size preferred)
    {
        var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        return new Size(
            Math.Min(preferred.Width, Math.Max(430, workArea.Width - 80)),
            Math.Min(preferred.Height, Math.Max(620, workArea.Height - 80)));
    }

    private sealed class NoOpScanProgress : IProgress<ScanProgress>
    {
        public static readonly NoOpScanProgress Instance = new();

        private NoOpScanProgress()
        {
        }

        public void Report(ScanProgress value)
        {
            value.DebugImage?.Dispose();
        }
    }
}
