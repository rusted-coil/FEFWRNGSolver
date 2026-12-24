using FEFWRNGSolver.Presentation;

namespace FEFWRNGSolver.UI;

public sealed partial class MainForm
{
    private (Button Calculate, Action Refresh, DataGridViewColumn NextSeed) ConfigureConsecutiveTab(
        TabPage tab, TextBox predictionSeed)
    {
        var model = m_ViewModel.Consecutive;
        var catalog = m_Text.Catalog;
        var layout = CreateResultLayout(rowCount: 4);
        tab.Controls.Add(layout);

        var inputs = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        var seed = AddField("SYS_GROWTH_SEED_INPUT", predictionSeed.Text, 86, value => predictionSeed.Text = value);
        predictionSeed.TextChanged += (_, _) => seed.Text = predictionSeed.Text;
        AddField("SYS_START_LEVEL", model.StartLevel, 40, value => model.StartLevel = value);
        AddField("SYS_END_LEVEL", model.EndLevel, 40, value => model.EndLevel = value);
        AddField("SYS_EXAM_COUNT", model.ExamCount, 56, value => model.ExamCount = value);
        layout.Controls.Add(inputs, 0, 0);
        inputs.SizeChanged += (_, _) => ArrangeInputLabels();
        m_Text.Bind(ArrangeInputLabels);
        layout.Controls.Add(CreateClassFilter(), 0, 1);

        var calculate = new Button();
        var error = new Label { AutoSize = true };
        var exportActions = CreateExportActions(model.CreateCsv, () => model.CsvFileName);
        layout.Controls.Add(CreateResultActions(calculate, error, exportActions), 0, 2);

        var grid = CreateResultGrid();
        m_Text.Bind(() => grid.AccessibleName = catalog["SYS_PREDICTION_RESULTS"]);
        var refreshChecks = AddResultChecks(grid, model.Checks);
        AddResultColumn(grid, () => catalog["SYS_RNG_ADVANCES"], 68, ConsecutiveLevelUpViewModel.AdvancesSortColumn);
        AddClassColumn(grid, ConsecutiveLevelUpViewModel.ClassSortColumn);
        AddExamColumn(grid);
        foreach (var (index, stat) in m_ViewModel.GrowthRates.Index())
            AddResultColumn(grid, () => stat.Name, 42, index).DefaultCellStyle.Format = "+0;-0;0";
        var nextSeedColumn = AddResultColumn(grid, () => catalog["SYS_NEXT_GROWTH_SEED"], 110);
        grid.CellValueNeeded += (_, e) =>
        {
            var rows = model.Results;
            if (e.RowIndex < 0 || e.RowIndex >= rows.Count)
                return;
            var row = rows[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => model.Checks.IsChecked(row),
                1 => row.Advances,
                2 => catalog.Job(row.ClassId),
                3 => catalog.Format("SYS_EXAM_MIN_PASS_RATE", row.MinimumExamPassRate),
                var column when column == nextSeedColumn.Index => row.NextGrowthSeed.ToString("X8"),
                _ => row.StatGains[e.ColumnIndex - 4]
            };
        };
        grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0 || !model.HasCalculated
                || grid.Columns[e.ColumnIndex].Tag is not int sortColumn)
                return;
            // 仮想グリッドの編集中のチェックが並べ替え前の行位置に残らないようにする。
            grid.EndEdit();
            model.SortBy(sortColumn);
            RefreshResults();
        };
        layout.Controls.Add(grid, 0, 3);
        calculate.Click += (_, _) =>
        {
            model.Calculate();
            RefreshResults();
        };
        m_Text.Bind(RefreshResults);
        return (calculate, RefreshResults, nextSeedColumn);

        TextBox AddField(string key, string value, int width, Action<string> update)
        {
            var field = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty
            };
            var input = AddInput(field, key, value, update);
            input.Width = width;
            inputs.Controls.Add(field);
            return input;
        }

        void ArrangeInputLabels()
        {
            var fields = inputs.Controls.Cast<FlowLayoutPanel>();
            int inlineWidth = fields.Sum(field => field.Controls.Cast<Control>().Sum(control =>
                (control is Label ? control.PreferredSize.Width : control.Width) + control.Margin.Horizontal));
            var direction = inlineWidth <= inputs.ClientSize.Width ? FlowDirection.LeftToRight : FlowDirection.TopDown;
            inputs.SuspendLayout();
            foreach (var field in fields)
                field.FlowDirection = direction;
            inputs.ResumeLayout();
        }

        void RefreshResults()
        {
            error.Text = model.ErrorMessage ?? (model.HasCalculated && model.Results.Count == 0
                ? catalog["SYS_PREDICTION_NO_MATCHES"] : "");
            exportActions.Enabled = model.HasCalculated;
            grid.RowCount = model.Results.Count;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.HeaderCell.SortGlyphDirection = model.HasCalculated && Equals(column.Tag, model.SortColumn)
                    ? (model.SortDescending ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
            }
            refreshChecks();
        }
    }
}
