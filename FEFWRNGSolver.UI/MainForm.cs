using System.Runtime.InteropServices;
using System.Text;
using FEFWRNGSolver.Presentation;

namespace FEFWRNGSolver.UI;

public sealed partial class MainForm : Form
{
    private const int FirstPredictionStatColumn = 5;
    private const int PredictionStatWidth = 40;
    private readonly WindowText m_Text;
    private readonly MainViewModel m_ViewModel;
    private readonly ToolTip m_CopyToast;
    private readonly Label m_Error = new() { AutoSize = true, ForeColor = SystemColors.WindowText };
    private readonly FlowLayoutPanel m_ExportActions;
    private readonly Action m_RefreshPredictionChecks;
    private readonly DataGridView m_Results = CreateResultGrid();
    private event Action? ClassComparisonChanged;

    private static DataGridView CreateResultGrid() => new()
    {
        Dock = DockStyle.Fill,
        VirtualMode = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize
    };

    public MainForm() : this(WindowsLanguages.Load(), WindowsLanguages.Save) { }

    private MainForm(LocalizationCatalog catalog, Action<string> saveLanguage)
    {
        InitializeComponent();
        m_CopyToast = new ToolTip(components!) { ShowAlways = true };
        m_Text = new WindowText(catalog, components!);
        var store = new FileUnitSettingsStore((key, path) => ShowWarning(catalog.Format(key, path)));
        var searchModel = new SeedSearchViewModel(store, catalog);
        m_ViewModel = searchModel.Settings;
        m_Text.Bind(() =>
        {
            Text = m_ViewModel.Title;
            m_Results.AccessibleName = catalog["SYS_PREDICTION_RESULTS"];
        });
        MinimumSize = new Size(660, 400);
        ClientSize = new Size(920, 720);

        var settings = new GrowthSettingsPanel(m_ViewModel, m_Text) { TabIndex = 0 };
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(20, 8), TabIndex = 1 };
        var prediction = new TabPage { AutoScrollMinSize = new Size(0, 475) };
        var consecutive = new TabPage();
        var search = new TabPage();
        m_Text.Bind(() => prediction.Text = catalog["SYS_PREDICTION_TAB"]);
        m_Text.Bind(() => consecutive.Text = catalog["SYS_CONSECUTIVE_TAB"]);
        m_Text.Bind(() => search.Text = catalog["SYS_SEARCH_TAB"]);
        var searchPanel = new SeedSearchPanel(searchModel, settings, m_Text) { Dock = DockStyle.Fill };
        search.Controls.Add(searchPanel);
        tabs.TabPages.Add(search);
        tabs.TabPages.Add(prediction);
        tabs.TabPages.Add(consecutive);
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        content.Controls.Add(tabs);
        content.Controls.Add(settings);
        Controls.Add(content);
        MainMenuStrip = CreateMenu(catalog, saveLanguage);
        Controls.Add(MainMenuStrip);

        var layout = CreateResultLayout(rowCount: 4);
        prediction.Controls.Add(layout);

        var inputs = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        var seedInput = AddInput(inputs, "SYS_GROWTH_SEED_INPUT", m_ViewModel.GrowthSeed, value => m_ViewModel.GrowthSeed = value);
        AddInput(inputs, "SYS_MAX_RNG_ADVANCES", m_ViewModel.MaxAdvances, value => m_ViewModel.MaxAdvances = value);
        layout.Controls.Add(inputs, 0, 0);
        layout.Controls.Add(CreatePredictionFilters(), 0, 1);

        var calculate = new Button();
        calculate.Click += (_, _) =>
        {
            m_ViewModel.Calculate();
            RefreshPredictionResults();
        };
        m_ExportActions = CreateExportActions(m_ViewModel.CreatePredictionCsv, () => m_ViewModel.PredictionCsvFileName);
        var (calculateConsecutive, refreshConsecutive, consecutiveNextSeed) = ConfigureConsecutiveTab(consecutive, seedInput);
        tabs.SelectedIndexChanged += (_, _) => AcceptButton = tabs.SelectedTab == prediction ? calculate
            : tabs.SelectedTab == consecutive ? calculateConsecutive : null;

        var numberFont = new Font("Consolas", m_Results.Font.SizeInPoints);
        m_Results.DefaultCellStyle.Font = numberFont;
        m_Results.Disposed += (_, _) => numberFont.Dispose();
        m_RefreshPredictionChecks = AddResultChecks(m_Results, m_ViewModel.Checks);
        AddResultColumn(m_Results, () => catalog["SYS_RNG_ADVANCES"], 68);
        AddClassColumn(m_Results);
        var growthSeedColumn = AddResultColumn(m_Results, () => catalog["SYS_GROWTH_SEED"], 90);
        AddExamColumn(m_Results);
        foreach (var stat in m_ViewModel.GrowthRates)
            AddResultColumn(m_Results, () => stat.Name, PredictionStatWidth);
        var nextSeedColumn = AddResultColumn(m_Results, () => catalog["SYS_NEXT_GROWTH_SEED"], 110);
        BindSeedMenu(growthSeedColumn, nextSeedColumn);
        BindSeedMenu(consecutiveNextSeed);
        m_Results.CellValueNeeded += OnResultCellValueNeeded;
        layout.Controls.Add(CreateResultActions(calculate, m_Error, m_ExportActions, CreateGrowthRollOption(numberFont)), 0, 2);
        layout.Controls.Add(m_Results, 0, 3);
        m_Text.Bind(RefreshPredictionResults);

        void ShowUnitTab()
        {
            seedInput.Text = m_ViewModel.GrowthSeed;
            RefreshPredictionResults();
            refreshConsecutive();
            if (seedInput.Text.Length == 0)
                tabs.SelectedTab = search;
            else if (tabs.SelectedTab != consecutive)
                tabs.SelectedTab = prediction;
        }

        m_ViewModel.UnitSelected += ShowUnitTab;
        searchPanel.SeedAdopted += AdoptSeed;

        void AdoptSeed(uint seed)
        {
            m_ViewModel.AdoptGrowthSeed(seed);
            ShowUnitTab();
        }

        void BindSeedMenu(DataGridViewColumn seedColumn, DataGridViewColumn? otherSeedColumn = null)
        {
            var grid = seedColumn.DataGridView!;
            var menu = new SeedCellMenu(grid, m_Text, AdoptSeed);
            components!.Add(menu);
            grid.CellContextMenuStripNeeded += (_, e) =>
            {
                if (e.RowIndex >= 0 && (e.ColumnIndex == seedColumn.Index || e.ColumnIndex == otherSeedColumn?.Index))
                    e.ContextMenuStrip = menu;
            };
        }
    }

    private MenuStrip CreateMenu(LocalizationCatalog catalog, Action<string> saveLanguage)
    {
        var menu = new MenuStrip();
        var settings = new ToolStripMenuItem();
        var languages = new ToolStripMenuItem();
        menu.Items.Add(settings);
        settings.DropDownItems.Add(languages);
        m_Text.Bind(() => settings.Text = catalog["SYS_SETTINGS"]);
        m_Text.Bind(() => languages.Text = catalog["SYS_LANGUAGE"]);
        foreach (var option in catalog.Languages)
        {
            var item = new ToolStripMenuItem(option.DisplayName);
            languages.DropDownItems.Add(item);
            m_Text.Bind(() => item.Checked = catalog.Code == option.Code);
            item.Click += (_, _) =>
            {
                catalog.Select(option.Code);
                m_Text.Refresh();
                try
                {
                    saveLanguage(option.Code);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ShowWarning(catalog["SYS_LANGUAGE_SAVE_ERROR"]);
                }
            };
        }
        return menu;
    }

    private void ShowWarning(string message)
    {
        TaskDialog.ShowDialog(this, new TaskDialogPage
        {
            Caption = Text, Text = message, Icon = TaskDialogIcon.Warning,
            Buttons = { new TaskDialogButton(m_Text.Catalog["SYS_OK"]) }
        });
    }

    private TextBox AddInput(FlowLayoutPanel panel, string key, string initialValue, Action<string> update)
    {
        var input = new TextBox { Text = initialValue };
        var label = m_Text.Label(key, input);
        label.Anchor = AnchorStyles.Left;
        input.TextChanged += (_, _) => update(input.Text);
        panel.Controls.Add(label);
        panel.Controls.Add(input);
        return input;
    }

    private GroupBox CreatePredictionFilters()
    {
        var group = new GroupBox { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        m_Text.Bind(() => group.Text = m_Text.Catalog["SYS_PREDICTION_FILTER"]);
        int statsPerColumn = (m_ViewModel.GrowthRates.Count + 1) / 2;
        var filters = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4 };
        for (int i = 0; i < 2; i++)
        {
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 1));
        }
        for (int i = 0; i < m_ViewModel.GrowthRates.Count; i++)
        {
            var stat = m_ViewModel.GrowthRates[i];
            var label = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
            var selector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            m_Text.Bind(() =>
            {
                label.Text = selector.AccessibleName = stat.Name;
                selector.Items.Clear();
                foreach (var option in m_ViewModel.GrowthConditionOptions)
                {
                    int index = selector.Items.Add(option.Name);
                    if (option.Value == stat.Condition)
                        selector.SelectedIndex = index;
                }
            });
            selector.SelectionChangeCommitted += (_, _) =>
                stat.Condition = m_ViewModel.GrowthConditionOptions[selector.SelectedIndex].Value;
            int column = i / statsPerColumn * 2;
            int row = i % statsPerColumn;
            filters.Controls.Add(label, column, row);
            filters.Controls.Add(selector, column + 1, row);
        }
        var counts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        var countLabel = m_Text.Label("SYS_FILTER_GROWTH_COUNT");
        countLabel.Anchor = AnchorStyles.Left;
        counts.Controls.Add(countLabel);
        AddCount("SYS_FILTER_MIN_GROWTH_COUNT", m_ViewModel.MinGrowthCount, value => m_ViewModel.MinGrowthCount = value);
        counts.Controls.Add(new Label { Text = "～", AutoSize = true, Anchor = AnchorStyles.Left });
        AddCount("SYS_FILTER_MAX_GROWTH_COUNT", m_ViewModel.MaxGrowthCount, value => m_ViewModel.MaxGrowthCount = value);
        filters.Controls.Add(counts, 0, statsPerColumn);
        filters.SetColumnSpan(counts, filters.ColumnCount);
        var classFilter = CreateClassFilter();
        filters.Controls.Add(classFilter, 0, statsPerColumn + 1);
        filters.SetColumnSpan(classFilter, filters.ColumnCount);
        group.Controls.Add(filters);
        return group;

        void AddCount(string key, int value, Action<int> update)
        {
            var input = new NumericUpDown { Maximum = m_ViewModel.GrowthRates.Count, Value = value, Width = 48 };
            m_Text.Bind(() => input.AccessibleName = m_Text.Catalog[key]);
            input.ValueChanged += (_, _) => update((int)input.Value);
            counts.Controls.Add(input);
        }
    }

    private FlowLayoutPanel CreateClassFilter()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        var consider = new CheckBox { AutoSize = true, Anchor = AnchorStyles.Left };
        var settings = new Button { AutoSize = true };
        panel.Controls.Add(consider);
        panel.Controls.Add(settings);
        m_Text.Bind(() =>
        {
            consider.Text = m_Text.Catalog["SYS_CONSIDER_CLASS_CHANGES"];
            settings.Text = m_Text.Catalog["SYS_SETTINGS"];
        });
        consider.Click += (_, _) =>
        {
            m_ViewModel.ConsiderClassChanges = consider.Checked;
            ClassComparisonChanged?.Invoke();
        };
        settings.Click += (_, _) =>
        {
            using var dialog = new PredictionClassDialog(m_ViewModel, m_Text.Catalog);
            dialog.ShowDialog(this);
        };
        m_ViewModel.UnitSelected += RefreshSelection;
        ClassComparisonChanged += RefreshSelection;
        RefreshSelection();
        return panel;

        void RefreshSelection()
        {
            consider.Enabled = settings.Enabled = !m_ViewModel.Setup.IsManual;
            consider.Checked = consider.Enabled && m_ViewModel.ConsiderClassChanges;
        }
    }

    private static TableLayoutPanel CreateResultLayout(int rowCount)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rowCount, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < layout.RowCount - 1; i++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return layout;
    }

    private Action AddResultChecks<TRow>(DataGridView grid, ResultChecks<TRow> checks)
    {
        var header = new CheckBox { AutoCheck = false, CheckAlign = ContentAlignment.MiddleCenter };
        var column = new DataGridViewCheckBoxColumn
        {
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Frozen = true,
            Width = grid.LogicalToDeviceUnits(26), Resizable = DataGridViewTriState.False
        };
        grid.Columns.Add(column);
        m_Text.Bind(() => header.AccessibleName = m_Text.Catalog["SYS_PREDICTION_CHECK"]);
        grid.Controls.Add(header);
        grid.Layout += (_, _) => header.Bounds = Rectangle.Inflate(
            grid.GetCellDisplayRectangle(column.Index, -1, false), -1, -1);
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty)
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValuePushed += (_, e) =>
        {
            if (e.ColumnIndex != column.Index || e.Value is not bool isChecked ||
                e.RowIndex < 0 || e.RowIndex >= checks.Rows.Count)
                return;
            checks.SetChecked(checks.Rows[e.RowIndex], isChecked);
            RefreshChecks();
        };
        grid.CellFormatting += (_, e) =>
        {
            if (!SystemInformation.HighContrast && e.CellStyle is { } style &&
                e.RowIndex >= 0 && e.RowIndex < checks.Rows.Count && checks.IsChecked(checks.Rows[e.RowIndex]))
                style.BackColor = Color.FromArgb(0xDE, 0xF2, 0xE9);
        };
        header.Click += (_, _) =>
        {
            if (MessageBox.Show(this, checks.Confirmation, Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return;
            checks.ToggleAll();
            RefreshChecks();
        };
        return RefreshChecks;

        void RefreshChecks()
        {
            header.Enabled = checks.Rows.Count > 0;
            header.CheckState = checks.State switch
            {
                true => CheckState.Checked, false => CheckState.Unchecked, null => CheckState.Indeterminate
            };
            grid.Invalidate();
        }
    }

    private CheckBox CreateGrowthRollOption(Font numberFont)
    {
        var showRolls = new CheckBox { AutoSize = true, Anchor = AnchorStyles.Left, Checked = m_ViewModel.ShowGrowthRolls };
        m_Text.Bind(() => showRolls.Text = m_Text.Catalog["SYS_SHOW_GROWTH_ROLLS"]);
        m_Text.BindToolTip(showRolls, "SYS_GROWTH_ROLLS_TOOLTIP");
        var gainFont = new Font(numberFont, FontStyle.Bold);
        m_Results.Disposed += (_, _) => gainFont.Dispose();
        m_Results.RowHeightInfoNeeded += (_, e) =>
            e.Height = showRolls.Checked ? gainFont.Height * 2 + 6 : m_Results.RowTemplate.Height;
        showRolls.CheckedChanged += (_, _) =>
        {
            m_ViewModel.ShowGrowthRolls = showRolls.Checked;
            if (m_Results.RowCount > 0)
                m_Results.UpdateRowHeightInfo(0, true);
            m_Results.Invalidate();
        };
        m_Results.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= m_ViewModel.Results.Count || e.CellStyle is not { } style)
                return;
            var row = m_ViewModel.Results[e.RowIndex];
            int index = e.ColumnIndex - FirstPredictionStatColumn;
            if (index < 0 || index >= row.StatGains.Length)
                return;
            if (showRolls.Checked)
            {
                style.WrapMode = DataGridViewTriState.True;
                style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            if (row.StatGains[index] > 0)
            {
                if (!SystemInformation.HighContrast)
                {
                    style.BackColor = Color.FromArgb(0xFF, 0xF6, 0xC7);
                    if (showRolls.Checked)
                        style.ForeColor = Color.FromArgb(0x12, 0x60, 0x47);
                }
                if (showRolls.Checked)
                    style.Font = gainFont;
            }
        };
        return showRolls;
    }

    private TableLayoutPanel CreateResultActions(Button calculate, Label error, FlowLayoutPanel exportActions,
        CheckBox? displayOption = null)
    {
        var actions = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4, RowCount = 1 };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        calculate.AutoSize = true;
        calculate.Anchor = AnchorStyles.Left;
        m_Text.Bind(() => calculate.Text = m_Text.Catalog["SYS_CALCULATE"]);
        error.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        actions.Controls.Add(calculate, 0, 0);
        if (displayOption is not null)
            actions.Controls.Add(displayOption, 1, 0);
        actions.Controls.Add(error, 2, 0);
        actions.Controls.Add(exportActions, 3, 0);
        return actions;
    }

    private FlowLayoutPanel CreateExportActions(Func<string> createCsv, Func<string> fileName)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right,
            Margin = Padding.Empty, WrapContents = false
        };
        var copy = new Button { AutoSize = true };
        var save = new Button { AutoSize = true };
        m_Text.Bind(() => copy.Text = m_Text.Catalog["SYS_COPY"]);
        m_Text.Bind(() => save.Text = m_Text.Catalog["SYS_SAVE"]);
        copy.Click += (_, _) => CopyCsv(copy, createCsv);
        save.Click += (_, _) => SaveCsv(fileName(), createCsv);
        panel.Controls.Add(copy);
        panel.Controls.Add(save);
        return panel;
    }

    private DataGridViewTextBoxColumn AddResultColumn(DataGridView grid, Func<string> header, int width, int? sortColumn = null)
    {
        var column = new DataGridViewTextBoxColumn
        {
            MinimumWidth = width, FillWeight = width, ReadOnly = true,
            Tag = sortColumn,
            SortMode = sortColumn.HasValue ? DataGridViewColumnSortMode.Programmatic : DataGridViewColumnSortMode.NotSortable
        };
        m_Text.Bind(() => column.HeaderText = header());
        grid.Columns.Add(column);
        return column;
    }

    private void AddClassColumn(DataGridView grid, int? sortColumn = null)
    {
        var column = AddResultColumn(grid, () => m_Text.Catalog["SYS_JOB"], 110, sortColumn);
        column.DefaultCellStyle.Font = grid.Font;
        m_Text.Bind(() => column.MinimumWidth = m_ViewModel.Setup.PredictionClassGroups
            .SelectMany(group => group.Classes)
            .Select(job => TextRenderer.MeasureText(job.Name, grid.Font).Width + 4)
            .Append(110).Max());
    }

    private void AddExamColumn(DataGridView grid)
    {
        var exam = AddResultColumn(grid, () => m_Text.Catalog["SYS_EXAM"], 42);
        exam.AutoSizeMode = DataGridViewAutoSizeColumnMode.ColumnHeader;
        m_Text.Bind(() => exam.MinimumWidth =
            TextRenderer.MeasureText(m_Text.Catalog.Format("SYS_EXAM_MIN_PASS_RATE", 100), grid.DefaultCellStyle.Font).Width + 4);
        m_Text.BindToolTip(exam, "SYS_EXAM_MIN_PASS_RATE_TOOLTIP");
    }

    private void RefreshPredictionResults()
    {
        UpdatePredictionMessage();
        m_ExportActions.Enabled = m_ViewModel.HasCalculated;
        m_Results.RowCount = m_ViewModel.Results.Count;
        m_RefreshPredictionChecks();
    }

    private void CopyCsv(Button copy, Func<string> createCsv)
    {
        m_CopyToast.Hide(copy);
        string message;
        int duration;
        try
        {
            Clipboard.SetText(createCsv());
            message = m_Text.Catalog["SYS_COPIED"];
            duration = 3000;
        }
        catch (Exception ex) when (ex is ExternalException or UnauthorizedAccessException)
        {
            const int clipboardCannotOpen = unchecked((int)0x800401D0);
            string reason = ex.HResult == clipboardCannotOpen ? m_Text.Catalog["SYS_CLIPBOARD_BUSY"] : ex.Message;
            if (string.IsNullOrWhiteSpace(reason))
                reason = $"0x{ex.HResult:X8}";
            message = m_Text.Catalog["SYS_COPY_ERROR"] + Environment.NewLine + reason;
            duration = 7000;
        }
        m_CopyToast.Show(message, copy, 0, copy.Height, duration);
    }

    private void SaveCsv(string fileName, Func<string> createCsv)
    {
        try
        {
            using var dialog = new SaveFileDialog
            {
                FileName = fileName,
                Filter = m_Text.Catalog["SYS_CSV_FILE"] + " (*.csv)|*.csv",
                DefaultExt = "csv",
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                File.WriteAllText(dialog.FileName, createCsv(), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException)
        {
            ShowWarning(m_Text.Catalog["SYS_CSV_SAVE_ERROR"]);
        }
    }

    private void UpdatePredictionMessage() =>
        m_Error.Text = m_ViewModel.ErrorMessage ?? (m_ViewModel.HasCalculated && m_ViewModel.Results.Count == 0
            ? m_Text.Catalog["SYS_PREDICTION_NO_MATCHES"] : "");

    private void OnResultCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        var results = m_ViewModel.Results;
        // 仮想グリッドは行を削除するときにも、直前の選択セルの値を要求する。
        if (e.RowIndex < 0 || e.RowIndex >= results.Count)
            return;
        var row = results[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => m_ViewModel.IsPredictionChecked(row),
            1 => row.Advances,
            2 => m_Text.Catalog.Job(row.ClassId),
            3 => row.GrowthSeed,
            4 => m_Text.Catalog.Format("SYS_EXAM_MIN_PASS_RATE", row.MinimumExamPassRate),
            var column when column == m_Results.ColumnCount - 1 => row.NextGrowthSeed,
            _ => m_ViewModel.GetPredictionStatText(row, e.ColumnIndex - FirstPredictionStatColumn, stackRoll: m_ViewModel.ShowGrowthRolls)
        };
    }
}
