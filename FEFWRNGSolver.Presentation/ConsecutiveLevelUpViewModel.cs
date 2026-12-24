using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using FEFWRNGSolver.App;

namespace FEFWRNGSolver.Presentation;

public sealed class ConsecutiveLevelUpViewModel
{
    public const int ClassSortColumn = -2;
    public const int AdvancesSortColumn = -1;
    private readonly MainViewModel m_Settings;
    private readonly LocalizationCatalog m_Text;
    private ValidationError? m_Error;
    private (string Seed, string ClassId, int Start, int End)? m_Source;
    private (int Start, int End)? m_CheckLevels;
    private IReadOnlyList<LevelUpTotalRow> m_Results = [];
    private string? m_ClassSortLanguage;

    internal ConsecutiveLevelUpViewModel(MainViewModel settings, LocalizationCatalog text)
    {
        (m_Settings, m_Text) = (settings, text);
        Checks = new(text, () => Results, row => new(row.GrowthSeed.ToString("X8"), row.ClassId),
            () => m_Settings.SaveSettings());
    }

    public ResultChecks<LevelUpTotalRow> Checks { get; }

    internal ConsecutiveCheckSettings? SavedChecks
    {
        get => m_CheckLevels is { } levels && !Checks.Saved.IsEmpty
            ? new(levels.Start, levels.End, Checks.Saved) : null;
        set
        {
            m_CheckLevels = value is null ? null : (value.StartLevel, value.EndLevel);
            Checks.Saved = value?.Checks ?? [];
        }
    }

    public string StartLevel { get; set; } = "20";
    public string EndLevel { get; set; } = "45";
    public string ExamCount { get; set; } = "15";
    public string? ErrorMessage => m_Error?.Translate(m_Text);
    public bool HasCalculated => m_Source.HasValue;
    public IReadOnlyList<LevelUpTotalRow> Results
    {
        get
        {
            if (SortColumn == ClassSortColumn && m_ClassSortLanguage != m_Text.Code)
                SortByClassName();
            return m_Results;
        }
    }
    // 能力列は画面での表示順（0～8）。
    public int SortColumn { get; private set; } = AdvancesSortColumn;
    public bool SortDescending { get; private set; }

    internal void Clear()
    {
        m_Source = null;
        m_Error = null;
        m_Results = [];
        Checks.ClearDisplay();
        SortColumn = AdvancesSortColumn;
        SortDescending = false;
    }

    public bool Calculate()
    {
        if (!m_Settings.TryReadSeed(out uint seed))
            return Fail(new("SYS_INVALID_GROWTH_SEED"));
        bool success = CalculateTotals(seed);
        m_Settings.SaveSettings(seed);
        return success;
    }

    private bool CalculateTotals(uint seed)
    {
        if (!TryReadInteger(StartLevel, out int start) || !TryReadInteger(EndLevel, out int end)
            || start < 1 || end > 99 || start > end)
            return Fail(new("SYS_INVALID_LEVEL_RANGE"));
        if (!TryReadInteger(ExamCount, out int exams) || exams is < 0 or > 10_000)
            return Fail(new("SYS_INVALID_EXAM_COUNT"));
        if (!m_Settings.TryGetPredictionClasses(out var candidates, out byte guarantee, out var error))
            return Fail(error);

        var totals = LevelUpSimulation.CalculateClassTotalsAtAdvances(seed, candidates, end - start, exams,
            m_Settings.GetCappedStatIndices(), guarantee);
        m_Results = totals.Select(row => row with
        {
            StatGains = m_Settings.GrowthRates.Select(stat => row.StatGains[stat.InternalIndex]).ToImmutableArray()
        }).ToArray();
        m_Source = (seed.ToString("X8"), m_Settings.Setup.ClassId, start, end);
        m_Error = null;
        SortColumn = AdvancesSortColumn;
        SortDescending = false;
        if (m_CheckLevels != (start, end))
            Checks.Saved = [];
        m_CheckLevels = (start, end);
        Checks.KeepCurrentRows();
        return true;
    }

    public void SortBy(int column)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(column, ClassSortColumn);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, m_Settings.GrowthRates.Count);
        SortDescending = column == SortColumn && !SortDescending;
        SortColumn = column;
        if (column == ClassSortColumn)
        {
            SortByClassName();
            return;
        }
        int SortValue(LevelUpTotalRow row) => column == AdvancesSortColumn ? row.Advances : row.StatGains[column];
        var ordered = SortDescending ? m_Results.OrderByDescending(SortValue) : m_Results.OrderBy(SortValue);
        m_Results = ordered.ThenBy(row => row.Advances).ToArray();
    }

    private void SortByClassName()
    {
        var comparer = StringComparer.Create(m_Text.Culture, ignoreCase: false);
        string ClassName(LevelUpTotalRow row) => m_Text.Job(row.ClassId);
        var ordered = SortDescending ? m_Results.OrderByDescending(ClassName, comparer) : m_Results.OrderBy(ClassName, comparer);
        m_Results = ordered.ThenBy(row => row.Advances).ToArray();
        m_ClassSortLanguage = m_Text.Code;
    }

    public string CsvFileName => m_Source is { } source
        ? m_Settings.GetCsvFileName(source.Seed, source.ClassId, $"_Lv{source.Start}-{source.End}") : "";

    public string CreateCsv()
    {
        var csv = new StringBuilder();
        string[] cells = [m_Text["SYS_RNG_ADVANCES"], m_Text["SYS_JOB"], m_Text["SYS_EXAM"],
            .. m_Settings.GrowthRates.Select(stat => stat.Name), m_Text["SYS_NEXT_GROWTH_SEED"],
            m_Text["SYS_PREDICTION_CHECK_HEADER"]];
        MainViewModel.AppendCsvRow(csv, cells);
        string mark = m_Text["SYS_PREDICTION_CHECK_MARK"];
        foreach (var row in Results)
        {
            cells[0] = row.Advances.ToString();
            cells[1] = m_Text.Job(row.ClassId);
            cells[2] = m_Text.Format("SYS_EXAM_MIN_PASS_RATE", row.MinimumExamPassRate);
            for (int i = 0; i < row.StatGains.Length; i++)
                cells[i + 3] = row.StatGains[i].ToString("+0;−0;0");
            cells[^2] = row.NextGrowthSeed.ToString("X8");
            cells[^1] = Checks.IsChecked(row) ? mark : "";
            MainViewModel.AppendCsvRow(csv, cells);
        }
        return csv.ToString();
    }

    private static bool TryReadInteger(string value, out int result) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);

    private bool Fail(ValidationError error)
    {
        m_Error = error;
        return false;
    }
}
