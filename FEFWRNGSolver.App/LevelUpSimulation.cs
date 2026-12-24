using System.Collections.Immutable;
using FEFWRNGSolver.Domain;

namespace FEFWRNGSolver.App;

public readonly record struct LevelUpStep(uint GrowthSeed, ImmutableArray<int> StatGains, uint NextGrowthSeed)
{
    public int MinimumExamPassRate => CertificationExam.GetMinimumPassRate(GrowthSeed);
    public ImmutableArray<StatRoll> StatRolls { get; init; } = [];
}

public sealed record LevelUpTotalRow(int Advances, int MinimumExamPassRate, ImmutableArray<int> StatGains)
{
    public string ClassId { get; init; } = "";
    public uint GrowthSeed { get; init; }
    public uint NextGrowthSeed { get; init; }
}

public static class LevelUpSimulation
{
    /// <summary>選択したユニット、兵種、動物、スキル補正から実効成長率を求めます。</summary>
    public static IEnumerable<LevelUpStep> Calculate(uint growthSeed, GrowthRateMasterData masterData,
        UnitGrowthSetup setup, int levelUpCount)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        var target = masterData.Units[setup.UnitId].GetGuaranteedStatCount(setup.IsPartThree);
        return Calculate(growthSeed, masterData.Calculate(setup), levelUpCount, [], target);
    }

    public static IEnumerable<LevelUpStep> Calculate(uint growthSeed, ImmutableArray<short> baseRates,
        GrowthSkillBonus skillBonus, int levelUpCount) =>
        Calculate(growthSeed, EffectiveGrowthRates.Calculate(baseRates.AsSpan(), skillBonus), levelUpCount);

    /// <summary>現在値0、全能力の上限99、最低保証なしで抽選成長を繰り返します。</summary>
    public static IEnumerable<LevelUpStep> Calculate(uint growthSeed, ImmutableArray<short> effectiveGrowthRates,
        int levelUpCount) => Calculate(growthSeed, effectiveGrowthRates, levelUpCount, []);

    /// <summary>指定した内部番号の能力は最初から上限に達した状態で、抽選成長を繰り返します。</summary>
    public static IEnumerable<LevelUpStep> Calculate(uint growthSeed, ImmutableArray<short> effectiveGrowthRates,
        int levelUpCount, ImmutableArray<int> cappedStatIndices, byte targetStatCount = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levelUpCount, 1);
        return Simulate(growthSeed, [("", effectiveGrowthRates)], levelUpCount - 1, cappedStatIndices, targetStatCount,
            carryStatGains: true).Select(result => result.Step);
    }

    /// <summary>能力値を固定し、乱数を0～maxAdvances回消費した各時点での次のレベルアップを予測します。</summary>
    public static IEnumerable<LevelUpStep> PredictAtAdvances(uint growthSeed, ImmutableArray<short> effectiveGrowthRates,
        int maxAdvances, ImmutableArray<int> cappedStatIndices, byte targetStatCount) =>
        PredictClassesAtAdvances(growthSeed, [("", effectiveGrowthRates)], maxAdvances, cappedStatIndices,
            targetStatCount).Select(result => result.Step);

    /// <summary>資格試験で指定回数だけ成長seedを進めた各時点から、連続レベルアップの上昇量を合計します。</summary>
    public static IEnumerable<LevelUpTotalRow> CalculateTotalsAtAdvances(uint growthSeed,
        ImmutableArray<short> effectiveGrowthRates, int levelUpCount, int maxAdvances,
        ImmutableArray<int> cappedStatIndices, byte targetStatCount) =>
        CalculateClassTotalsAtAdvances(growthSeed, [("", effectiveGrowthRates)], levelUpCount, maxAdvances,
            cappedStatIndices, targetStatCount);

    /// <summary>各消費数の同じ成長seedから候補兵種ごとに連続レベルアップし、消費数・候補順で返します。</summary>
    public static IEnumerable<LevelUpTotalRow> CalculateClassTotalsAtAdvances(uint growthSeed,
        IReadOnlyList<(string ClassId, ImmutableArray<short> Rates)> classes, int levelUpCount, int maxAdvances,
        ImmutableArray<int> cappedStatIndices, byte targetStatCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(levelUpCount);
        ArgumentOutOfRangeException.ThrowIfNegative(maxAdvances);
        if (classes.Count == 0)
            yield break;
        var statCaps = GetGainCaps(cappedStatIndices);
        var candidates = new List<(string ClassId, ImmutableArray<short> Rates, int MaxGain)>(classes.Count);
        foreach (var (classId, rates) in classes)
        {
            if (rates.Length != statCaps.Length)
                throw new ArgumentException("実効成長率を9個指定してください。", nameof(classes));
            candidates.Add((classId, rates, statCaps.Where((_, i) => rates[i] > 0).Sum()));
        }
        // 終了時のseedは兵種や成長結果によらず、試験を1回増やすと同じ乱数列上を1つ進む。
        uint endSeed = growthSeed;
        for (int level = 0; level < levelUpCount; level++)
            endSeed = RandomLevelUp.GetNextGrowthSeed(endSeed);
        for (int remaining = maxAdvances; remaining >= 0; remaining--)
        {
            int passRate = CertificationExam.GetMinimumPassRate(growthSeed, out uint nextExamSeed);
            foreach (var (classId, rates, maxGain) in candidates)
            {
                var gains = CalculateTotalGains(growthSeed, rates, levelUpCount, statCaps, targetStatCount, maxGain);
                yield return new(maxAdvances - remaining, passRate, gains)
                    { ClassId = classId, GrowthSeed = growthSeed, NextGrowthSeed = endSeed };
            }
            growthSeed = nextExamSeed;
            endSeed = levelUpCount == 0 ? nextExamSeed : RandomLevelUp.GetNextGrowthSeed(endSeed);
        }
    }

    private static ImmutableArray<int> CalculateTotalGains(uint growthSeed, ImmutableArray<short> rates,
        int levelUpCount, int[] statCaps, byte targetStatCount, int remainingGain)
    {
        var totals = new int[statCaps.Length];
        for (int level = 0; level < levelUpCount && remainingGain > 0; level++)
        {
            var step = RandomLevelUp.Calculate(growthSeed, rates.AsSpan(), totals, statCaps, targetStatCount);
            growthSeed = step.NextGrowthSeed;
            for (int i = 0; i < totals.Length; i++)
            {
                totals[i] += step.StatGains[i];
                remainingGain -= step.StatGains[i];
            }
        }
        return [.. totals];
    }

    /// <summary>各消費数の同じ成長seedから候補兵種をそれぞれ予測し、消費数・候補順で返します。</summary>
    public static IEnumerable<(int Advances, string ClassId, LevelUpStep Step)> PredictClassesAtAdvances(uint growthSeed,
        IReadOnlyList<(string ClassId, ImmutableArray<short> Rates)> classes, int maxAdvances,
        ImmutableArray<int> cappedStatIndices, byte targetStatCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxAdvances);
        return Simulate(growthSeed, classes, maxAdvances, cappedStatIndices, targetStatCount, carryStatGains: false);
    }

    private static IEnumerable<(int Advances, string ClassId, LevelUpStep Step)> Simulate(uint growthSeed,
        IReadOnlyList<(string ClassId, ImmutableArray<short> Rates)> classes,
        int maxAdvances, ImmutableArray<int> cappedStatIndices, byte targetStatCount, bool carryStatGains)
    {
        if (classes.Count == 0)
            yield break;
        var statCaps = GetGainCaps(cappedStatIndices);
        var currentStats = new int[statCaps.Length];
        for (int remaining = maxAdvances; remaining >= 0; remaining--)
        {
            uint nextSeed = growthSeed;
            foreach (var (classId, rates) in classes)
            {
                var result = RandomLevelUp.Calculate(growthSeed, rates.AsSpan(), currentStats, statCaps, targetStatCount,
                    recordRolls: !carryStatGains);
                yield return (maxAdvances - remaining, classId,
                    new(growthSeed, result.StatGains, result.NextGrowthSeed) { StatRolls = result.StatRolls });
                nextSeed = result.NextGrowthSeed;
                if (carryStatGains)
                {
                    for (int i = 0; i < currentStats.Length; i++)
                        currentStats[i] += result.StatGains[i];
                }
            }
            growthSeed = nextSeed;
        }
    }

    // 開始時から上限の能力は増分の上限を0とし、すべての能力を開始時との差分で扱う。
    private static int[] GetGainCaps(ImmutableArray<int> cappedStatIndices)
    {
        var caps = Enumerable.Repeat(99, 9).ToArray();
        foreach (int index in cappedStatIndices)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(cappedStatIndices));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, caps.Length, nameof(cappedStatIndices));
            caps[index] = 0;
        }
        return caps;
    }
}
