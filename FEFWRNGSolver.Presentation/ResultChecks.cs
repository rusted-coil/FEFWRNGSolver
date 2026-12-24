using System.Collections.Immutable;

namespace FEFWRNGSolver.Presentation;

public sealed class ResultChecks<TRow>
{
    private readonly LocalizationCatalog m_Text;
    private readonly Func<IReadOnlyList<TRow>> m_GetRows;
    private readonly Func<TRow, PredictionCheck> m_GetKey;
    private readonly Action m_Save;

    internal ResultChecks(LocalizationCatalog text, Func<IReadOnlyList<TRow>> getRows,
        Func<TRow, PredictionCheck> getKey, Action save) =>
        (m_Text, m_GetRows, m_GetKey, m_Save) = (text, getRows, getKey, save);

    internal ImmutableHashSet<PredictionCheck> Saved { get; set; } = [];
    public IReadOnlyList<TRow> Rows => m_GetRows();

    // null は一部の行だけがチェックされている状態。
    public bool? State { get; private set; } = false;
    public string Confirmation => m_Text.Format(State == false
        ? "SYS_CONFIRM_CHECK_PREDICTIONS" : "SYS_CONFIRM_UNCHECK_PREDICTIONS", Rows.Count);

    public bool IsChecked(TRow row) => !Saved.IsEmpty && Saved.Contains(m_GetKey(row));

    public void SetChecked(TRow row, bool isChecked)
    {
        var key = m_GetKey(row);
        if (isChecked == Saved.Contains(key))
            return;
        Saved = isChecked ? Saved.Add(key) : Saved.Remove(key);
        UpdateState();
        m_Save();
    }

    public void ToggleAll()
    {
        if (Rows.Count == 0)
            return;
        bool check = State == false;
        Saved = check ? Rows.Select(m_GetKey).ToImmutableHashSet() : [];
        State = check;
        m_Save();
    }

    // ユニット変更やseed採用で表示を消すときは、次の計算まで保存済みのチェックを残す。
    internal void ClearDisplay() => State = false;

    internal void KeepCurrentRows()
    {
        if (!Saved.IsEmpty)
            Saved = Saved.Intersect(Rows.Select(m_GetKey));
        UpdateState();
    }

    private void UpdateState() => State = Saved.IsEmpty ? false : Rows.All(IsChecked) ? true : null;
}
