using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace BitcoinHashrateBenchmark;

internal sealed class MainForm : Form
{
    private static Color BackgroundColor = Color.White;
    private static Color PanelColor = Color.White;
    private static Color MutedColor = Color.FromArgb(96, 96, 96);
    private static Color AccentColor = SystemColors.Highlight;
    private static Color TextColor = Color.Black;

    private readonly ComboBox durationBox = new();
    private readonly ComboBox benchmarkModeBox = new();
    private readonly NumericUpDown threadCountBox = new();
    private readonly Button startButton = new();
    private readonly Button clearHistoryButton = new();
    private readonly Button exportHistoryButton = new();
    private readonly Button copyHistoryButton = new();
    private readonly Button submitLeaderboardButton = new();
    private readonly Button refreshLeaderboardButton = new();
    private readonly TextBox leaderboardUrlBox = new();
    private readonly TextBox cpuModelBox = new();
    private readonly ComboBox architectureBox = new();
    private readonly ComboBox leaderboardTypeBox = new();
    private readonly ComboBox themeBox = new();
    private readonly ComboBox accentColorBox = new();
    private readonly NumericUpDown fontSizeBox = new();
    private readonly NumericUpDown customDurationBox = new();
    private readonly NumericUpDown customThreadCountBox = new();
    private readonly NumericUpDown bandwidthWorkingSetBox = new();
    private readonly NumericUpDown latencyWorkingSetBox = new();
    private readonly TextBox developerCodeBox = new();
    private readonly Button unlockSettingsButton = new();
    private readonly Button saveCustomizationButton = new();
    private readonly Panel customizationPanel = new();
    private readonly Dictionary<Control, float> originalFontSizes = new();
    private readonly Label statusLabel = new();
    private readonly Label settingsStatusLabel = new();
    private readonly Label historyStatusLabel = new();
    private readonly Label historyComparisonLabel = new();
    private readonly Label leaderboardStatusLabel = new();
    private readonly Label deviceModelCaption = new();
    private readonly Label threadCountCaption = new();
    private readonly ListBox historyList = new();
    private readonly ListBox leaderboardList = new();
    private Label rateLabel = new();
    private Label hashesLabel = new();
    private Label elapsedLabel = new();
    private readonly ProgressBar progressBar = new();
    private readonly System.Windows.Forms.Timer displayTimer = new() { Interval = 250 };
    private readonly BenchmarkHistoryStore historyStore = new();
    private readonly LeaderboardSettingsStore leaderboardSettingsStore = new();
    private readonly AppSettingsStore appSettingsStore = new();
    private AppSettings appSettings = new();
    private Label rateCaption = new();
    private Label workCaption = new();
    private CancellationTokenSource? runCancellation;
    private Stopwatch? runStopwatch;
    private BenchmarkResult? latestResult;
    private long latestHashes;
    private TimeSpan latestElapsed;
    private int selectedSeconds;
    private int latestThreadCount;
    private bool infiniteRun;
    private bool stoppedByUser;
    private string latestBenchmarkType = "cpu";
    private string latestBackend = "windows-sha256";

    public MainForm()
    {
        Text = "Bitcoin Hashrate Benchmark v1.2.0-beta.1";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(620, 560);
        Size = new Size(860, 680);
        BackColor = BackgroundColor;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10);

        try
        {
            appSettings = appSettingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            settingsStatusLabel.Text = $"Could not load preferences: {exception.Message}";
        }
        SetPalette();
        BuildInterface();
        ApplyTheme();
        LoadHistory();
        LoadLeaderboardSettings();
        displayTimer.Tick += (_, _) => UpdateElapsed();
    }

    private void BuildInterface()
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(14, 6),
            Font = new Font("Segoe UI", 10)
        };
        Controls.Add(tabs);

        var benchmarkPage = new TabPage("Benchmark") { BackColor = BackgroundColor };
        var benchmarkLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = BackgroundColor
        };
        benchmarkLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        benchmarkLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        benchmarkPage.Controls.Add(benchmarkLayout);

        var heading = new Panel { Dock = DockStyle.Fill, BackColor = BackgroundColor };
        heading.Controls.Add(new Label
        {
            Text = "Bitcoin Hashrate Benchmark",
            Font = new Font("Segoe UI Semibold", 19, FontStyle.Bold),
            ForeColor = Color.Black,
            AutoSize = true,
            Location = new Point(0, 0)
        });
        heading.Controls.Add(new Label
        {
            Text = "Local CPU/GPU and memory benchmark · Version 1.2.0 beta",
            Font = new Font("Segoe UI", 10),
            ForeColor = MutedColor,
            AutoSize = true,
            Location = new Point(2, 36)
        });
        heading.Controls.Add(new Label
        {
            Text = "SAFETY NOTE: GPU and memory tests may be inaccurate; stop if your device gets hot or sluggish.",
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(150, 70, 0),
            AutoSize = true,
            Location = new Point(2, 61)
        });
        benchmarkLayout.Controls.Add(heading, 0, 0);

        var settings = CreateCard();
        var settingsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 8, 14, 8),
            ColumnCount = 3,
            RowCount = 4,
            BackColor = PanelColor
        };
        settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        settingsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        settingsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        settingsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        settingsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        settings.Controls.Add(settingsGrid);
        settingsGrid.Controls.Add(CreateCaption("BENCHMARK DEVICE"), 0, 0);
        settingsGrid.Controls.Add(CreateCaption("TEST DURATION"), 1, 0);
        threadCountCaption.Text = "CPU LOGICAL THREADS";
        threadCountCaption.Dock = DockStyle.Fill;
        threadCountCaption.TextAlign = ContentAlignment.BottomLeft;
        threadCountCaption.ForeColor = MutedColor;
        settingsGrid.Controls.Add(threadCountCaption, 2, 0);
        benchmarkModeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        benchmarkModeBox.Items.AddRange(["CPU", "GPU (Direct3D 12)", "Memory bandwidth", "Memory latency"]);
        benchmarkModeBox.SelectedIndex = 0;
        StyleInput(benchmarkModeBox);
        benchmarkModeBox.SelectedIndexChanged += (_, _) => UpdateBenchmarkMode();
        settingsGrid.Controls.Add(benchmarkModeBox, 0, 1);
        durationBox.DropDownStyle = ComboBoxStyle.DropDownList;
        durationBox.Items.AddRange(["5 seconds", "10 seconds", "30 seconds", "Infinite"]);
        durationBox.SelectedIndex = 1;
        StyleInput(durationBox);
        settingsGrid.Controls.Add(durationBox, 1, 1);
        threadCountBox.Minimum = 1;
        threadCountBox.Maximum = Math.Clamp(Environment.ProcessorCount, 1, 256);
        threadCountBox.Value = Math.Clamp(Environment.ProcessorCount, 1, 256);
        threadCountBox.ThousandsSeparator = true;
        StyleInput(threadCountBox);
        settingsGrid.Controls.Add(threadCountBox, 2, 1);
        settingsGrid.Controls.Add(CreateCaption("BANDWIDTH WORKING SET (MiB)"), 0, 2);
        settingsGrid.Controls.Add(CreateCaption("LATENCY WORKING SET (MiB)"), 1, 2);
        ConfigureWorkingSetBox(bandwidthWorkingSetBox, appSettings.BandwidthWorkingSetMiB);
        ConfigureWorkingSetBox(latencyWorkingSetBox, appSettings.LatencyWorkingSetMiB);
        settingsGrid.Controls.Add(bandwidthWorkingSetBox, 0, 3);
        settingsGrid.Controls.Add(latencyWorkingSetBox, 1, 3);
        bandwidthWorkingSetBox.ValueChanged += (_, _) => SaveWorkingSetSettings();
        latencyWorkingSetBox.ValueChanged += (_, _) => SaveWorkingSetSettings();
        benchmarkLayout.Controls.Add(settings, 0, 1);

        var results = CreateCard();
        var resultsLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 10, 14, 10),
            ColumnCount = 3,
            RowCount = 1,
            BackColor = PanelColor
        };
        for (var index = 0; index < 3; index++)
        {
            resultsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        }
        resultsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        resultsLayout.Controls.Add(CreateMetric("HASH RATE", out rateCaption, out rateLabel), 0, 0);
        resultsLayout.Controls.Add(CreateMetric("TOTAL HASHES", out workCaption, out hashesLabel), 1, 0);
        resultsLayout.Controls.Add(CreateMetric("ELAPSED", out _, out elapsedLabel), 2, 0);
        results.Controls.Add(resultsLayout);
        benchmarkLayout.Controls.Add(results, 0, 2);

        progressBar.Dock = DockStyle.Fill;
        progressBar.Style = ProgressBarStyle.Continuous;
        progressBar.ForeColor = AccentColor;
        progressBar.Margin = new Padding(2, 10, 2, 10);
        benchmarkLayout.Controls.Add(progressBar, 0, 3);

        statusLabel.Text = "Ready when you are.";
        statusLabel.Dock = DockStyle.Fill;
        statusLabel.ForeColor = MutedColor;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        benchmarkLayout.Controls.Add(statusLabel, 0, 4);

        var benchmarkActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BackgroundColor
        };
        startButton.Text = "Start benchmark";
        startButton.UseVisualStyleBackColor = true;
        startButton.FlatStyle = FlatStyle.Standard;
        startButton.Font = new Font("Segoe UI", 10);
        startButton.Size = new Size(160, 34);
        startButton.Click += async (_, _) => await ToggleBenchmarkAsync();
        benchmarkActions.Controls.Add(startButton);
        benchmarkLayout.Controls.Add(benchmarkActions, 0, 5);

        var historyPage = new TabPage("Recent runs") { BackColor = BackgroundColor };
        var historyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            ColumnCount = 4,
            RowCount = 4,
            BackColor = BackgroundColor
        };
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        historyPage.Controls.Add(historyLayout);
        historyLayout.Controls.Add(new Label
        {
            Text = "Recent runs (last 10)",
            Dock = DockStyle.Fill,
            ForeColor = Color.Black,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 12, FontStyle.Bold)
        }, 0, 0);
        clearHistoryButton.Text = "Clear";
        clearHistoryButton.Enabled = false;
        clearHistoryButton.Dock = DockStyle.Fill;
        clearHistoryButton.UseVisualStyleBackColor = true;
        clearHistoryButton.FlatStyle = FlatStyle.Standard;
        clearHistoryButton.Click += (_, _) => ClearHistory();
        exportHistoryButton.Text = "Export CSV";
        exportHistoryButton.Dock = DockStyle.Fill;
        exportHistoryButton.UseVisualStyleBackColor = true;
        exportHistoryButton.FlatStyle = FlatStyle.Standard;
        exportHistoryButton.Click += (_, _) => ExportHistoryCsv();
        copyHistoryButton.Text = "Copy latest";
        copyHistoryButton.Enabled = false;
        copyHistoryButton.Dock = DockStyle.Fill;
        copyHistoryButton.UseVisualStyleBackColor = true;
        copyHistoryButton.FlatStyle = FlatStyle.Standard;
        copyHistoryButton.Click += (_, _) => CopyLatestRunSummary();
        historyLayout.Controls.Add(copyHistoryButton, 1, 0);
        historyLayout.Controls.Add(exportHistoryButton, 2, 0);
        historyLayout.Controls.Add(clearHistoryButton, 3, 0);
        historyList.Dock = DockStyle.Fill;
        historyList.BackColor = PanelColor;
        historyList.ForeColor = Color.Black;
        historyList.BorderStyle = BorderStyle.FixedSingle;
        historyList.HorizontalScrollbar = true;
        historyLayout.Controls.Add(historyList, 0, 1);
        historyLayout.SetColumnSpan(historyList, 4);
        historyStatusLabel.Text = "Saved locally on this PC.";
        historyStatusLabel.ForeColor = MutedColor;
        historyStatusLabel.Dock = DockStyle.Fill;
        historyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        historyLayout.Controls.Add(historyStatusLabel, 0, 2);
        historyLayout.SetColumnSpan(historyStatusLabel, 4);
        historyComparisonLabel.ForeColor = MutedColor;
        historyComparisonLabel.Dock = DockStyle.Fill;
        historyComparisonLabel.TextAlign = ContentAlignment.MiddleLeft;
        historyLayout.Controls.Add(historyComparisonLabel, 0, 3);
        historyLayout.SetColumnSpan(historyComparisonLabel, 4);
        tabs.TabPages.Add(benchmarkPage);
        tabs.TabPages.Add(historyPage);

        var leaderboardPage = new TabPage("Leaderboard") { BackColor = BackgroundColor };
        var leaderboardLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = BackgroundColor
        };
        leaderboardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leaderboardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        leaderboardPage.Controls.Add(leaderboardLayout);
        leaderboardLayout.Controls.Add(new Label
        {
            Text = "Public leaderboard · submissions are unverified",
            Dock = DockStyle.Fill,
            ForeColor = Color.Black,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 12, FontStyle.Bold)
        }, 0, 0);

        var leaderboardSettings = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 96,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = PanelColor
        };
        leaderboardSettings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        leaderboardSettings.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        leaderboardSettings.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leaderboardSettings.Padding = new Padding(12);
        leaderboardSettings.Controls.Add(CreateCaption("SERVICE URL"), 0, 0);
        leaderboardUrlBox.PlaceholderText = LeaderboardSettingsStore.DefaultServiceUrl;
        leaderboardUrlBox.AccessibleName = "Public leaderboard service URL";
        StyleInput(leaderboardUrlBox);
        leaderboardSettings.Controls.Add(leaderboardUrlBox, 0, 1);
        leaderboardLayout.Controls.Add(leaderboardSettings, 0, 1);

        var deviceDetails = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = BackgroundColor
        };
        deviceDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        deviceDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12));
        deviceDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        deviceDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        deviceDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        deviceModelCaption.Text = "CPU MODEL (EDITABLE)";
        deviceModelCaption.Dock = DockStyle.Fill;
        deviceModelCaption.TextAlign = ContentAlignment.BottomLeft;
        deviceModelCaption.ForeColor = MutedColor;
        deviceDetails.Controls.Add(deviceModelCaption, 0, 0);
        deviceDetails.Controls.Add(CreateCaption("ARCHITECTURE"), 2, 0);
        cpuModelBox.Text = DetectCpuModel();
        cpuModelBox.AccessibleName = "CPU model; edit before submitting if incorrect";
        StyleInput(cpuModelBox);
        deviceDetails.Controls.Add(cpuModelBox, 0, 1);
        architectureBox.DropDownStyle = ComboBoxStyle.DropDownList;
        architectureBox.Items.AddRange(["ARM64", "ARM32", "x64", "x86", "Other", "Unknown"]);
        architectureBox.SelectedItem = DetectArchitecture();
        architectureBox.AccessibleName = "Processor architecture";
        StyleInput(architectureBox);
        deviceDetails.Controls.Add(architectureBox, 2, 1);
        leaderboardLayout.Controls.Add(deviceDetails, 0, 2);

        var leaderboardActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BackgroundColor,
            Padding = new Padding(0, 4, 0, 0)
        };
        submitLeaderboardButton.Text = "Submit latest run";
        submitLeaderboardButton.Enabled = false;
        submitLeaderboardButton.Width = 150;
        submitLeaderboardButton.Height = 36;
        submitLeaderboardButton.Click += async (_, _) => await SubmitLatestRunAsync();
        leaderboardActions.Controls.Add(submitLeaderboardButton);
        leaderboardTypeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        leaderboardTypeBox.Items.AddRange(["CPU", "GPU"]);
        leaderboardTypeBox.SelectedIndex = 0;
        leaderboardTypeBox.Width = 80;
        leaderboardTypeBox.Height = 36;
        leaderboardTypeBox.SelectedIndexChanged += async (_, _) => await RefreshLeaderboardAsync();
        leaderboardActions.Controls.Add(leaderboardTypeBox);
        refreshLeaderboardButton.Text = "Refresh results";
        refreshLeaderboardButton.Width = 120;
        refreshLeaderboardButton.Height = 36;
        refreshLeaderboardButton.Click += async (_, _) => await RefreshLeaderboardAsync();
        leaderboardActions.Controls.Add(refreshLeaderboardButton);
        leaderboardLayout.Controls.Add(leaderboardActions, 0, 3);
        leaderboardList.Dock = DockStyle.Fill;
        leaderboardList.BackColor = PanelColor;
        leaderboardList.ForeColor = Color.Black;
        leaderboardList.BorderStyle = BorderStyle.FixedSingle;
        leaderboardList.HorizontalScrollbar = true;
        leaderboardLayout.Controls.Add(leaderboardList, 0, 4);
        leaderboardStatusLabel.Text = "Submitting is optional. Public entries are unverified.";
        leaderboardStatusLabel.ForeColor = MutedColor;
        leaderboardStatusLabel.Dock = DockStyle.Fill;
        leaderboardStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        leaderboardLayout.Controls.Add(leaderboardStatusLabel, 0, 5);
        tabs.TabPages.Add(leaderboardPage);
        tabs.TabPages.Add(BuildSettingsPage());
    }

    private TabPage BuildSettingsPage()
    {
        var page = new TabPage("Settings") { BackColor = BackgroundColor };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            ColumnCount = 1,
            RowCount = 5,
            BackColor = BackgroundColor
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        page.Controls.Add(layout);

        var heading = new Label
        {
            Text = "Appearance and developer settings",
            Dock = DockStyle.Fill,
            ForeColor = TextColor,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 13, FontStyle.Bold)
        };
        layout.Controls.Add(heading, 0, 0);

        themeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        themeBox.Items.AddRange(["Light", "Dark"]);
        themeBox.SelectedItem = appSettings.Theme == "dark" ? "Dark" : "Light";
        StyleInput(themeBox);
        themeBox.SelectedIndexChanged += (_, _) =>
        {
            appSettings = appSettings with
            {
                Theme = themeBox.SelectedItem?.ToString()?.ToLowerInvariant() ?? "light"
            };
            SaveAppSettings();
            SetPalette();
            ApplyTheme();
        };
        layout.Controls.Add(themeBox, 0, 1);

        var codeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BackgroundColor,
            Padding = new Padding(0, 6, 0, 0)
        };
        developerCodeBox.Width = 260;
        developerCodeBox.PlaceholderText = "Developer code";
        developerCodeBox.UseSystemPasswordChar = true;
        StyleInput(developerCodeBox);
        codeRow.Controls.Add(developerCodeBox);
        unlockSettingsButton.Text = appSettings.CustomizationUnlocked ? "Settings unlocked" : "Unlock settings";
        unlockSettingsButton.AutoSize = true;
        unlockSettingsButton.Click += async (_, _) => await UnlockDeveloperSettingsAsync();
        codeRow.Controls.Add(unlockSettingsButton);
        layout.Controls.Add(codeRow, 0, 2);

        customizationPanel.Dock = DockStyle.Fill;
        customizationPanel.Visible = appSettings.CustomizationUnlocked;
        var customizationLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 5,
            BackColor = PanelColor,
            Padding = new Padding(14)
        };
        customizationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        customizationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var index = 0; index < 5; index++)
        {
            customizationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        }

        customizationLayout.Controls.Add(CreateCaption("ACCENT COLOR"), 0, 0);
        accentColorBox.DropDownStyle = ComboBoxStyle.DropDownList;
        accentColorBox.Items.AddRange(["Green", "Blue", "Purple", "Orange"]);
        accentColorBox.SelectedItem = char.ToUpperInvariant(appSettings.AccentColor[0]) + appSettings.AccentColor[1..];
        StyleInput(accentColorBox);
        customizationLayout.Controls.Add(accentColorBox, 1, 0);
        customizationLayout.Controls.Add(CreateCaption("FONT SIZE"), 0, 1);
        fontSizeBox.Minimum = 8;
        fontSizeBox.Maximum = 20;
        fontSizeBox.DecimalPlaces = 0;
        fontSizeBox.Value = appSettings.FontSize;
        StyleInput(fontSizeBox);
        customizationLayout.Controls.Add(fontSizeBox, 1, 1);
        customizationLayout.Controls.Add(CreateCaption("CUSTOM DURATION (SECONDS)"), 0, 2);
        customDurationBox.Minimum = 1;
        customDurationBox.Maximum = 86_400;
        customDurationBox.Value = appSettings.CustomDurationSeconds;
        StyleInput(customDurationBox);
        customizationLayout.Controls.Add(customDurationBox, 1, 2);
        customizationLayout.Controls.Add(CreateCaption("CUSTOM CPU THREADS"), 0, 3);
        customThreadCountBox.Minimum = 1;
        customThreadCountBox.Maximum = 256;
        customThreadCountBox.Value = appSettings.CustomThreadCount;
        StyleInput(customThreadCountBox);
        customizationLayout.Controls.Add(customThreadCountBox, 1, 3);
        saveCustomizationButton.Text = "Save customization";
        saveCustomizationButton.Click += (_, _) => SaveCustomization();
        customizationLayout.Controls.Add(saveCustomizationButton, 0, 4);
        customizationLayout.SetColumnSpan(saveCustomizationButton, 2);
        customizationPanel.Controls.Add(customizationLayout);
        layout.Controls.Add(customizationPanel, 0, 3);

        if (string.IsNullOrEmpty(settingsStatusLabel.Text))
        {
            settingsStatusLabel.Text = "To get the code, pay the developer or ask nicely for a secret code.";
        }
        settingsStatusLabel.Dock = DockStyle.Fill;
        settingsStatusLabel.ForeColor = MutedColor;
        settingsStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(settingsStatusLabel, 0, 4);
        if (appSettings.CustomizationUnlocked)
        {
            EnableCustomization();
        }

        return page;
    }

    private async Task UnlockDeveloperSettingsAsync()
    {
        var code = developerCodeBox.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            settingsStatusLabel.Text = "Enter the developer code to continue.";
            return;
        }

        unlockSettingsButton.Enabled = false;
        settingsStatusLabel.Text = "Checking developer code...";
        try
        {
            await LeaderboardClient.VerifyDeveloperCodeAsync(leaderboardUrlBox.Text, code);
            appSettings = appSettings with { CustomizationUnlocked = true };
            EnableCustomization();
            settingsStatusLabel.Text = "Developer customization settings unlocked for this session.";
        }
        catch (Exception exception) when (
            exception is HttpRequestException or UriFormatException or JsonException or TaskCanceledException or
                InvalidOperationException)
        {
            settingsStatusLabel.Text = $"Could not verify developer code: {exception.Message}";
        }
        finally
        {
            developerCodeBox.Clear();
            unlockSettingsButton.Enabled = true;
        }
    }

    private void EnableCustomization()
    {
        customizationPanel.Visible = true;
        unlockSettingsButton.Text = "Settings unlocked";
        threadCountBox.Maximum = 256;
        if (!durationBox.Items.Contains("Custom (developer setting)"))
        {
            durationBox.Items.Add("Custom (developer setting)");
        }

        threadCountBox.Value = Math.Min(threadCountBox.Maximum, appSettings.CustomThreadCount);
    }

    private void SaveCustomization()
    {
        appSettings = appSettings with
        {
            AccentColor = accentColorBox.SelectedItem?.ToString()?.ToLowerInvariant() ?? "green",
            FontSize = fontSizeBox.Value,
            CustomDurationSeconds = (int)customDurationBox.Value,
            CustomThreadCount = (int)customThreadCountBox.Value
        };
        if (!SaveAppSettings())
        {
            return;
        }

        threadCountBox.Value = appSettings.CustomThreadCount;
        SetPalette();
        ApplyTheme();
        settingsStatusLabel.Text = "Customization saved.";
    }

    private bool SaveAppSettings()
    {
        try
        {
            appSettingsStore.Save(appSettings);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            settingsStatusLabel.Text = $"Could not save preferences: {exception.Message}";
            return false;
        }
    }

    private void SetPalette()
    {
        var dark = appSettings.Theme == "dark";
        BackgroundColor = dark ? Color.FromArgb(15, 23, 42) : Color.FromArgb(241, 245, 249);
        PanelColor = dark ? Color.FromArgb(30, 41, 59) : Color.White;
        MutedColor = dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139);
        TextColor = dark ? Color.FromArgb(248, 250, 252) : Color.FromArgb(15, 23, 42);
        AccentColor = appSettings.AccentColor switch
        {
            "blue" => dark ? Color.FromArgb(96, 165, 250) : Color.FromArgb(37, 99, 235),
            "purple" => dark ? Color.FromArgb(192, 132, 252) : Color.FromArgb(124, 58, 237),
            "orange" => dark ? Color.FromArgb(251, 146, 60) : Color.FromArgb(234, 88, 12),
            _ => dark ? Color.FromArgb(74, 222, 128) : Color.FromArgb(22, 163, 74)
        };
    }

    private void ApplyTheme()
    {
        BackColor = BackgroundColor;
        ForeColor = TextColor;
        foreach (Control control in Controls)
        {
            ApplyControlTheme(control);
        }

        if (originalFontSizes.Count == 0)
        {
            CaptureFontSizes(this);
        }

        var fontScale = appSettings.CustomizationUnlocked ? (float)appSettings.FontSize / 10 : 1;
        foreach (var (control, baseSize) in originalFontSizes)
        {
            control.Font = new Font(control.Font.FontFamily, baseSize * fontScale, control.Font.Style);
        }
    }

    private void ApplyControlTheme(Control control)
    {
        switch (control)
        {
            case TabPage:
            case TableLayoutPanel:
            case FlowLayoutPanel:
                control.BackColor = BackgroundColor;
                break;
            case TabControl:
                control.BackColor = BackgroundColor;
                control.ForeColor = TextColor;
                break;
            case Form:
                control.BackColor = BackgroundColor;
                control.ForeColor = TextColor;
                break;
            case Panel:
            case ListBox:
                control.BackColor = PanelColor;
                control.ForeColor = TextColor;
                break;
            case TextBox:
            case ComboBox:
            case NumericUpDown:
                control.BackColor = appSettings.Theme == "dark"
                    ? Color.FromArgb(17, 28, 48)
                    : Color.White;
                control.ForeColor = TextColor;
                break;
            case Label label:
                var baseFontSize = originalFontSizes.TryGetValue(label, out var savedSize)
                    ? savedSize
                    : label.Font.Size;
                label.ForeColor = baseFontSize <= 9
                    || label == statusLabel
                    || label == historyStatusLabel
                    || label == leaderboardStatusLabel
                    || label == settingsStatusLabel
                    ? MutedColor
                    : TextColor;
                break;
            case Button button:
                button.UseVisualStyleBackColor = false;
                button.BackColor = AccentColor;
                button.ForeColor = appSettings.Theme == "dark" ? BackgroundColor : TextColor;
                break;
        }

        foreach (Control child in control.Controls)
        {
            ApplyControlTheme(child);
        }

        if (control is ProgressBar progress)
        {
            progress.ForeColor = AccentColor;
        }
    }

    private void CaptureFontSizes(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            originalFontSizes.TryAdd(control, control.Font.Size);
            CaptureFontSizes(control);
        }
    }

    private async Task ToggleBenchmarkAsync()
    {
        if (runCancellation is not null)
        {
            stoppedByUser = true;
            runCancellation.Cancel();
            statusLabel.Text = "Stopping benchmark...";
            startButton.Enabled = false;
            return;
        }

        infiniteRun = string.Equals(durationBox.SelectedItem?.ToString(), "Infinite", StringComparison.Ordinal);
        selectedSeconds = infiniteRun ? 0 : durationBox.SelectedItem?.ToString() switch
        {
            "5 seconds" => 5,
            "30 seconds" => 30,
            "Custom (developer setting)" => appSettings.CustomDurationSeconds,
            _ => 10
        };
        stoppedByUser = false;
        var previousBenchmarkType = latestBenchmarkType;
        var hadLatestResult = latestResult.HasValue;
        var useGpu = benchmarkModeBox.SelectedIndex == 1;
        var useMemory = benchmarkModeBox.SelectedIndex is 2 or 3;
        var nextBenchmarkType = useGpu ? "gpu" : useMemory ? "memory" : "cpu";
        if (hadLatestResult && previousBenchmarkType != nextBenchmarkType)
        {
            deviceModelCaption.Text = useGpu
                ? "GPU MODEL (EDITABLE)"
                : useMemory ? "MEMORY DEVICE" : "CPU MODEL (EDITABLE)";
            cpuModelBox.Text = useGpu ? "Unreported GPU" : useMemory ? "System memory" : DetectCpuModel();
        }
        latestBenchmarkType = nextBenchmarkType;
        latestBackend = useGpu
            ? GpuHashRateBenchmark.Backend
            : useMemory
                ? benchmarkModeBox.SelectedIndex == 2 ? "ram-bandwidth" : "ram-latency"
                : "windows-sha256";
        latestThreadCount = useGpu || useMemory ? 1 : (int)threadCountBox.Value;
        latestResult = null;
        submitLeaderboardButton.Enabled = false;
        latestHashes = 0;
        latestElapsed = TimeSpan.Zero;
        rateCaption.Text = latestBenchmarkType == "memory"
            ? benchmarkModeBox.SelectedIndex == 2 ? "MEMORY BANDWIDTH" : "MEMORY LATENCY"
            : "HASH RATE";
        workCaption.Text = latestBackend == "ram-bandwidth"
            ? "BYTES READ + WRITTEN"
            : latestBackend == "ram-latency" ? "MEMORY ACCESSES" : "TOTAL HASHES";
        rateLabel.Text = latestBenchmarkType == "memory" ? "0 MiB/s" : "0 H/s";
        hashesLabel.Text = "0";
        elapsedLabel.Text = "0.0 s";
        progressBar.Value = 0;

        runCancellation = new CancellationTokenSource();
        runStopwatch = Stopwatch.StartNew();
        displayTimer.Start();
        startButton.Text = "Stop benchmark";
        statusLabel.Text = infiniteRun
            ? $"Running {latestBenchmarkType.ToUpperInvariant()} benchmark until you stop it..."
            : $"Running {latestBenchmarkType.ToUpperInvariant()} benchmark for {selectedSeconds} seconds...";
        SetInputsEnabled(false);
        progressBar.Style = infiniteRun ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;

        var progress = new Progress<BenchmarkProgress>(UpdateProgress);

        try
        {
            var duration = infiniteRun ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(selectedSeconds);
            var result = useGpu
                ? await GpuHashRateBenchmark.RunAsync(duration, progress, runCancellation.Token)
                : useMemory
                    ? await MemoryBenchmark.RunAsync(
                        benchmarkModeBox.SelectedIndex == 2
                            ? MemoryBenchmarkKind.Bandwidth
                            : MemoryBenchmarkKind.Latency,
                        duration,
                        benchmarkModeBox.SelectedIndex == 2
                            ? (int)bandwidthWorkingSetBox.Value
                            : (int)latencyWorkingSetBox.Value,
                        progress,
                        runCancellation.Token)
                    : await HashRateBenchmark.RunAsync(
                        duration,
                        latestThreadCount,
                        progress,
                        runCancellation.Token);
            UpdateProgress(new BenchmarkProgress(result.Hashes, result.Elapsed));
            statusLabel.Text = stoppedByUser
                ? "Benchmark stopped and saved."
                : "Benchmark complete.";
            var isPersonalBest = SaveHistory(new BenchmarkHistoryEntry(
                DateTimeOffset.Now,
                latestThreadCount,
                result.Hashes,
                result.Elapsed.TotalSeconds)
            {
                BenchmarkType = latestBenchmarkType,
                Backend = latestBackend,
                WorkingSetMiB = useMemory
                    ? benchmarkModeBox.SelectedIndex == 2
                        ? (int)bandwidthWorkingSetBox.Value
                        : (int)latencyWorkingSetBox.Value
                    : null
            });
            if (isPersonalBest)
            {
                statusLabel.Text = "Personal best! Your latest score leads its matching benchmark settings.";
            }
            if ((!stoppedByUser || infiniteRun) && !useMemory)
            {
                latestResult = result;
                var elapsedSeconds = result.Elapsed.TotalSeconds;
                submitLeaderboardButton.Enabled = elapsedSeconds is >= 1 and <= 604_800;
                if (!submitLeaderboardButton.Enabled)
                {
                    statusLabel.Text = "Run saved locally; public submissions support runs from 1 second to 7 days.";
                }
            }
        }
        catch (OperationCanceledException) when (stoppedByUser && latestBenchmarkType == "memory")
        {
            statusLabel.Text = "Benchmark stopped during memory test setup.";
        }
        catch (Exception exception)
        {
            statusLabel.Text = $"Benchmark failed: {exception.Message}";
        }
        finally
        {
            displayTimer.Stop();
            runStopwatch?.Stop();
            runStopwatch = null;
            runCancellation.Dispose();
            runCancellation = null;
            SetInputsEnabled(true);
            startButton.Enabled = true;
            startButton.Text = "Start benchmark";
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = latestResult.HasValue ? 100 : 0;
        }
    }

    private void UpdateProgress(BenchmarkProgress progress)
    {
        latestHashes = progress.Hashes;
        latestElapsed = progress.Elapsed;
        var rate = progress.Elapsed.TotalSeconds > 0 ? progress.Hashes / progress.Elapsed.TotalSeconds : 0;
        rateLabel.Text = FormatCurrentRate(rate);
        hashesLabel.Text = progress.Hashes.ToString("N0");
        elapsedLabel.Text = $"{progress.Elapsed.TotalSeconds:F1} s";
        if (!infiniteRun)
        {
            progressBar.Value = Math.Clamp(
                (int)(progress.Elapsed.TotalSeconds / selectedSeconds * 100),
                0,
                100);
        }
    }

    private void UpdateElapsed()
    {
        if (runStopwatch is null)
        {
            return;
        }

        var elapsedTime = latestBenchmarkType == "memory" ? latestElapsed : runStopwatch.Elapsed;
        elapsedLabel.Text = $"{elapsedTime.TotalSeconds:F1} s";
        if (elapsedTime.TotalSeconds > 0)
        {
            rateLabel.Text = FormatCurrentRate(latestHashes / elapsedTime.TotalSeconds);
        }

        if (!infiniteRun)
        {
            progressBar.Value = Math.Clamp(
                (int)(elapsedTime.TotalSeconds / selectedSeconds * 100),
                0,
                100);
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        benchmarkModeBox.Enabled = enabled;
        durationBox.Enabled = enabled;
        threadCountBox.Enabled = enabled && benchmarkModeBox.SelectedIndex == 0;
        bandwidthWorkingSetBox.Enabled = enabled && benchmarkModeBox.SelectedIndex == 2;
        latencyWorkingSetBox.Enabled = enabled && benchmarkModeBox.SelectedIndex == 3;
    }

    private void UpdateBenchmarkMode()
    {
        var gpuSelected = benchmarkModeBox.SelectedIndex == 1;
        var memorySelected = benchmarkModeBox.SelectedIndex is 2 or 3;
        threadCountBox.Enabled = !gpuSelected && !memorySelected && runCancellation is null;
        bandwidthWorkingSetBox.Enabled = benchmarkModeBox.SelectedIndex == 2 && runCancellation is null;
        latencyWorkingSetBox.Enabled = benchmarkModeBox.SelectedIndex == 3 && runCancellation is null;
        threadCountCaption.Text = gpuSelected
            ? "GPU DISPATCH"
            : memorySelected ? "MEMORY TEST" : "CPU LOGICAL THREADS";
        if (latestResult.HasValue)
        {
            statusLabel.Text = $"Device details describe the latest {latestBenchmarkType.ToUpperInvariant()} run.";
            return;
        }

        deviceModelCaption.Text = gpuSelected
            ? "GPU MODEL (EDITABLE)"
            : memorySelected ? "MEMORY DEVICE" : "CPU MODEL (EDITABLE)";
        cpuModelBox.Text = gpuSelected
            ? "Unreported GPU"
            : memorySelected ? "System memory" : DetectCpuModel();
        if (runCancellation is null)
        {
            statusLabel.Text = gpuSelected
                ? "Requires a Direct3D 12 GPU. Stop if your device gets hot or sluggish."
                : memorySelected
                    ? $"Bandwidth uses two {bandwidthWorkingSetBox.Value} MiB buffers; latency uses a "
                        + $"{latencyWorkingSetBox.Value} MiB chain and setup array. Stop if your device gets hot or sluggish."
                    : "Ready when you are.";
        }
    }

    private static void ConfigureWorkingSetBox(NumericUpDown box, int value)
    {
        box.Minimum = 8;
        box.Maximum = 256;
        box.Increment = 8;
        box.Value = value;
        box.Enabled = false;
        box.ThousandsSeparator = true;
        StyleInput(box);
    }

    private void SaveWorkingSetSettings()
    {
        appSettings = appSettings with
        {
            BandwidthWorkingSetMiB = (int)bandwidthWorkingSetBox.Value,
            LatencyWorkingSetMiB = (int)latencyWorkingSetBox.Value
        };
        SaveAppSettings();
        if (runCancellation is null && benchmarkModeBox.SelectedIndex is 2 or 3)
        {
            UpdateBenchmarkMode();
        }
    }

    private void LoadHistory()
    {
        try
        {
            RenderHistory(historyStore.Load());
            historyStatusLabel.Text = "Saved locally on this PC.";
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            clearHistoryButton.Enabled = true;
            historyStatusLabel.Text = $"Could not load history; use Clear to remove it: {exception.Message}";
        }
    }

    private void LoadLeaderboardSettings()
    {
        try
        {
            leaderboardUrlBox.Text = leaderboardSettingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            leaderboardStatusLabel.Text = $"Could not load leaderboard settings: {exception.Message}";
        }
    }

    private async Task RefreshLeaderboardAsync()
    {
        try
        {
            SaveLeaderboardUrl();
            refreshLeaderboardButton.Enabled = false;
            leaderboardStatusLabel.Text = "Loading public results...";
            var benchmarkType = leaderboardTypeBox.SelectedItem?.ToString()?.ToLowerInvariant() ?? "cpu";
            var entries = await LeaderboardClient.GetAsync(leaderboardUrlBox.Text, benchmarkType);
            leaderboardList.BeginUpdate();
            leaderboardList.Items.Clear();
            foreach (var entry in entries)
            {
                var crown = entry.CategoryRank == 1 ? "👑 " : "";
                leaderboardList.Items.Add(
                    $"{crown}{entry.HashesPerSecond:N0} H/s | {entry.BenchmarkType.ToUpperInvariant()} · {entry.Backend} | "
                    + $"{entry.Architecture} | {entry.CpuModel} | {entry.SubmittedAt.LocalDateTime:g} | "
                    + $"{entry.VerificationStatus}");
            }
            leaderboardList.EndUpdate();
            leaderboardStatusLabel.Text = entries.Count == 0
                ? "No public results yet."
                : $"Showing {entries.Count} {benchmarkType.ToUpperInvariant()} results, sorted by hashes per second.";
        }
        catch (Exception exception) when (
            exception is HttpRequestException or UriFormatException or JsonException or TaskCanceledException or
                InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            leaderboardStatusLabel.Text = $"Could not load leaderboard: {exception.Message}";
        }
        finally
        {
            refreshLeaderboardButton.Enabled = true;
        }
    }

    private async Task SubmitLatestRunAsync()
    {
        if (latestResult is not { } result)
        {
            leaderboardStatusLabel.Text = "Complete a benchmark before submitting a result.";
            return;
        }

        var confirmation = MessageBox.Show(
            this,
            $"This will publicly share your {(latestBenchmarkType == "gpu" ? "GPU" : "CPU")} model, architecture, "
            + "benchmark type, backend, hash count, speed, thread count, "
            + "and submission date. The result will be marked unverified. Continue?",
            "Submit public result",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);
        if (confirmation != DialogResult.Yes) return;

        try
        {
            SaveLeaderboardUrl();
            submitLeaderboardButton.Enabled = false;
            leaderboardStatusLabel.Text = "Submitting result...";
            await LeaderboardClient.SubmitAsync(
                leaderboardUrlBox.Text,
                new LeaderboardSubmission(
                    string.IsNullOrWhiteSpace(cpuModelBox.Text) ? "Unreported" : cpuModelBox.Text.Trim(),
                    architectureBox.SelectedItem?.ToString() ?? "Unknown",
                    "windows",
                    latestBenchmarkType,
                    latestBackend,
                    result.Hashes,
                    result.Elapsed.TotalSeconds,
                    latestThreadCount));
            leaderboardStatusLabel.Text = "Result submitted as unverified.";
            await RefreshLeaderboardAsync();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or UriFormatException or JsonException or TaskCanceledException or
                InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            leaderboardStatusLabel.Text = $"Could not submit result: {exception.Message}";
        }
        finally
        {
            submitLeaderboardButton.Enabled = latestResult.HasValue;
        }
    }

    private void SaveLeaderboardUrl()
    {
        leaderboardSettingsStore.Save(leaderboardUrlBox.Text);
    }

    private static string DetectCpuModel()
    {
        try
        {
            return Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString",
                null) as string
                ?? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")
                ?? "Unreported";
        }
        catch (Exception exception) when (
            exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "Unreported";
        }
    }

    private static string DetectArchitecture() =>
        RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "ARM64",
            Architecture.Arm => "ARM32",
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            _ => "Unknown"
        };

    private bool SaveHistory(BenchmarkHistoryEntry entry)
    {
        try
        {
            var history = historyStore.Add(entry);
            RenderHistory(history);
            var isPersonalBest = IsPersonalBest(history, 0);
            historyStatusLabel.Text = isPersonalBest
                ? "Personal best! Run saved locally."
                : "Run saved locally.";
            return isPersonalBest;
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            historyStatusLabel.Text = $"Could not save history: {exception.Message}";
            return false;
        }
    }

    private void CopyLatestRunSummary()
    {
        try
        {
            var latest = historyStore.Load().FirstOrDefault();
            if (latest is null)
            {
                historyStatusLabel.Text = "There are no runs to copy.";
                return;
            }

            var (score, scoreUnit, workUnit, _) = GetHistoryScore(latest);
            var benchmark = latest.BenchmarkType.ToUpperInvariant();
            var configuration = latest.BenchmarkType switch
            {
                "cpu" => $"{latest.ThreadCount} threads",
                "memory" when latest.WorkingSetMiB.HasValue => $"{latest.WorkingSetMiB} MiB working set",
                _ => latest.Backend
            };
            var summary = string.Join(
                Environment.NewLine,
                "Bitcoin Hashrate Benchmark",
                $"{benchmark} · {latest.Backend} · {configuration}",
                $"{FormatMetric(score, scoreUnit)} · {latest.Hashes:N0} {workUnit}",
                $"{latest.ElapsedSeconds:F1} seconds · {latest.CompletedAt.LocalDateTime:g}",
                "Copied locally; nothing was published.");
            Clipboard.SetText(summary);
            historyStatusLabel.Text = "Latest run copied to clipboard; nothing was published.";
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or UnauthorizedAccessException or JsonException
                or System.Runtime.InteropServices.ExternalException or ThreadStateException)
        {
            historyStatusLabel.Text = $"Could not copy latest run: {exception.Message}";
        }
    }

    private void ClearHistory()
    {
        try
        {
            historyStore.Clear();
            RenderHistory([]);
            historyStatusLabel.Text = "Run history cleared.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            historyStatusLabel.Text = $"Could not clear history: {exception.Message}";
        }
    }

    private void ExportHistoryCsv()
    {
        try
        {
            var entries = historyStore.Load();
            if (entries.Count == 0)
            {
                historyStatusLabel.Text = "There are no runs to export.";
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv",
                FileName = "bitcoin-hashrate-history.csv",
                AddExtension = true,
                DefaultExt = "csv",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            var lines = new List<string>
            {
                "completedAt,benchmarkType,backend,threads,workingSetMiB,work,workUnit,elapsedSeconds,score,scoreUnit"
            };
            lines.AddRange(entries.Select(entry =>
            {
                var (score, scoreUnit, workUnit, _) = GetHistoryScore(entry);
                var work = EscapeCsv(entry.Hashes.ToString(CultureInfo.InvariantCulture));
                return string.Join(",",
                    EscapeCsv(entry.CompletedAt.ToString("O", CultureInfo.InvariantCulture)),
                    EscapeCsv(entry.BenchmarkType),
                    EscapeCsv(entry.Backend),
                    entry.ThreadCount.ToString(CultureInfo.InvariantCulture),
                    entry.WorkingSetMiB?.ToString(CultureInfo.InvariantCulture) ?? "",
                    work,
                    EscapeCsv(workUnit),
                    entry.ElapsedSeconds.ToString("F3", CultureInfo.InvariantCulture),
                    score.ToString("F3", CultureInfo.InvariantCulture),
                    EscapeCsv(scoreUnit));
            }));
            File.WriteAllText(
                dialog.FileName,
                string.Join(Environment.NewLine, lines),
                new System.Text.UTF8Encoding(false));
            historyStatusLabel.Text = $"Exported {entries.Count} run(s) to CSV.";
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            historyStatusLabel.Text = $"Could not export history: {exception.Message}";
        }
    }

    private static string EscapeCsv(string value)
    {
        var formulaValue = value.TrimStart();
        var safeValue = formulaValue.Length > 0 && formulaValue[0] is '=' or '+' or '-' or '@'
            ? $"'{value}"
            : value;
        return $"\"{safeValue.Replace("\"", "\"\"")}\"";
    }

    private void RenderHistory(IEnumerable<BenchmarkHistoryEntry> entries)
    {
        var history = entries.ToList();
        historyList.BeginUpdate();
        historyList.Items.Clear();
        for (var index = 0; index < history.Count; index++)
        {
            var entry = history[index];
            var benchmarkType = entry.BenchmarkType.ToUpperInvariant();
            var personalBest = IsPersonalBest(history, index) ? " | PERSONAL BEST" : string.Empty;
            if (entry.BenchmarkType == "memory")
            {
                var rate = entry.HashesPerSecond;
                var memoryResult = entry.Backend == "ram-bandwidth"
                    ? $"{rate / 1_048_576:F2} MiB/s read + write"
                    : $"{(rate > 0 ? 1_000_000_000 / rate : 0):F2} ns/access";
                historyList.Items.Add(
                    $"{entry.CompletedAt.LocalDateTime:g} | MEMORY · {entry.Backend} | "
                    + $"{entry.ElapsedSeconds:F1} s | {memoryResult}{personalBest}");
            }
            else
            {
                var benchmarkDetails = entry.BenchmarkType == "cpu"
                    ? $"{entry.ThreadCount} threads"
                    : entry.Backend;
                historyList.Items.Add(
                    $"{entry.CompletedAt.LocalDateTime:g} | {benchmarkType} · {entry.Backend} | "
                    + $"{entry.ElapsedSeconds:F1} s | {benchmarkDetails} | {entry.Hashes:N0} hashes | "
                    + $"{FormatRate(entry.HashesPerSecond)}{personalBest}");
            }
        }
        historyList.EndUpdate();
        clearHistoryButton.Enabled = historyList.Items.Count > 0;
        copyHistoryButton.Enabled = historyList.Items.Count > 0;
        historyComparisonLabel.Text = CompareRecentRuns(history);
    }

    private static bool IsPersonalBest(IReadOnlyList<BenchmarkHistoryEntry> history, int index)
    {
        var entry = history[index];
        var (score, _, _, higherIsBetter) = GetHistoryScore(entry);
        for (var otherIndex = 0; otherIndex < history.Count; otherIndex++)
        {
            if (otherIndex == index || !AreCompatibleRuns(entry, history[otherIndex]))
            {
                continue;
            }

            var (otherScore, _, _, _) = GetHistoryScore(history[otherIndex]);
            if (higherIsBetter
                    ? otherScore > score || (otherScore == score && otherIndex < index)
                    : otherScore < score || (otherScore == score && otherIndex < index))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreCompatibleRuns(BenchmarkHistoryEntry first, BenchmarkHistoryEntry second) =>
        first.BenchmarkType == second.BenchmarkType
        && first.Backend == second.Backend
        && (first.BenchmarkType != "cpu" || first.ThreadCount == second.ThreadCount)
        && (first.BenchmarkType != "memory" || first.WorkingSetMiB == second.WorkingSetMiB);

    private static string FormatMetric(double score, string unit) =>
        unit == "H/s" ? FormatRate(score) : $"{score:F2} {unit}";

    private string CompareRecentRuns(IReadOnlyList<BenchmarkHistoryEntry> history)
    {
        if (history.Count < 2) return "Comparison: complete another compatible run to compare scores.";

        var latest = history[0];
        var previous = history.Skip(1).FirstOrDefault(entry => AreCompatibleRuns(latest, entry));
        if (previous is null) return "Comparison: no recent run with a matching benchmark configuration.";

        var (latestScore, unit, _, higherIsBetter) = GetHistoryScore(latest);
        var (previousScore, _, _, _) = GetHistoryScore(previous);
        var improvement = previousScore > 0
            ? (latestScore / previousScore - 1) * (higherIsBetter ? 100 : -100)
            : 0;
        var comparison = previousScore > 0
            ? $"{improvement:+0.0;-0.0;0.0}% {(improvement >= 0 ? "faster" : "slower")}"
            : "previous score unavailable";
        return $"Latest compatible run: {latestScore:F2} {unit} vs {previousScore:F2} {unit} "
            + $"({comparison}; {previous.CompletedAt.LocalDateTime:g}).";
    }

    private static (double Score, string ScoreUnit, string WorkUnit, bool HigherIsBetter) GetHistoryScore(
        BenchmarkHistoryEntry entry) =>
        entry.Backend switch
        {
            "ram-bandwidth" => (entry.HashesPerSecond / 1_048_576, "MiB/s", "bytes read + written", true),
            "ram-latency" => (entry.HashesPerSecond > 0 ? 1_000_000_000 / entry.HashesPerSecond : 0,
                "ns/access", "memory accesses", false),
            _ => (entry.HashesPerSecond, "H/s", "hashes", true)
        };

    private string FormatCurrentRate(double workPerSecond)
    {
        if (latestBenchmarkType != "memory")
        {
            return FormatRate(workPerSecond);
        }

        return latestBackend == "ram-bandwidth"
            ? $"{workPerSecond / 1_048_576:F2} MiB/s"
            : $"{(workPerSecond > 0 ? 1_000_000_000 / workPerSecond : 0):F2} ns/access";
    }

    private static string FormatRate(double hashesPerSecond) =>
        hashesPerSecond >= 1_000_000
            ? $"{hashesPerSecond / 1_000_000:F2} MH/s"
            : hashesPerSecond >= 1_000
                ? $"{hashesPerSecond / 1_000:F2} kH/s"
                : $"{hashesPerSecond:F0} H/s";

    private static Panel CreateCard() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = PanelColor,
        Padding = new Padding(0),
        Margin = new Padding(0, 0, 0, 12)
    };

    private static Label CreateCaption(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.BottomLeft,
        ForeColor = MutedColor,
        Font = new Font("Segoe UI Semibold", 8, FontStyle.Bold),
        Margin = new Padding(0, 0, 0, 4)
    };

    private static Panel CreateMetric(string title, out Label caption, out Label value)
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = PanelColor };
        caption = new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = MutedColor,
            Font = new Font("Segoe UI Semibold", 8, FontStyle.Bold),
            Location = new Point(0, 1)
        };
        panel.Controls.Add(caption);
        value = new Label
        {
            Text = "—",
            AutoSize = true,
            ForeColor = TextColor,
            Font = new Font("Segoe UI Semibold", 16, FontStyle.Bold),
            Location = new Point(0, 23)
        };
        panel.Controls.Add(value);
        return panel;
    }

    private static void StyleInput(Control control)
    {
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0);
        control.BackColor = Color.White;
        control.ForeColor = TextColor;
        control.Font = new Font("Segoe UI", 10);
    }
}
