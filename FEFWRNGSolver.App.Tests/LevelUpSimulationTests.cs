using System.Collections.Immutable;
using FEFWRNGSolver.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FEFWRNGSolver.App.Tests;

[TestClass]
public sealed class LevelUpSimulationTests
{
    [TestMethod]
    public void KeepsSelectedSkillBonusForEveryLevelUp()
    {
        var setup = new UnitGrowthSetup("PID_ムウ", "JID_戦車兵", SkillBonus: GrowthSkillBonus.CharioteersPath35);
        var steps = LevelUpSimulation.Calculate(0, GrowthRateMasterData.Default, setup, levelUpCount: 46);

        ImmutableArray<short> expectedRates = [70, 60, 25, 70, 50, 35, 60, 30, 55];
        var expected = LevelUpSimulation.Calculate(0, expectedRates, levelUpCount: 46, cappedStatIndices: [], targetStatCount: 2);
        CollectionAssert.AreEqual(expected.SelectMany(step => step.StatGains).ToArray(),
            steps.SelectMany(step => step.StatGains).ToArray());
    }

    [TestMethod]
    public void TotalsStartEachSequenceAfterTheSpecifiedNumberOfExams()
    {
        var rates = Enumerable.Repeat((short)50, 9).ToImmutableArray();
        var rows = LevelUpSimulation.CalculateTotalsAtAdvances(123456789, rates, 5, 1, [], 1).ToArray();

        Assert.AreEqual(2, rows.Length);
        Assert.AreEqual(0, rows[0].Advances);
        Assert.AreEqual(1, rows[1].Advances);
        Assert.AreEqual(CertificationExam.GetMinimumPassRate(123456789), rows[0].MinimumExamPassRate);
        Assert.AreEqual(CertificationExam.GetMinimumPassRate(286067900), rows[1].MinimumExamPassRate);
        CollectionAssert.AreEqual(new[] { 2, 0, 3, 1, 3, 3, 3, 1, 3 }, rows[0].StatGains.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 0, 2, 2, 3, 3, 2, 1, 4 }, rows[1].StatGains.ToArray());
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void ZeroAndOneLevelUseTheSameExamAndGrowthSettingsAsPrediction(int levelUpCount)
    {
        ImmutableArray<short> rates = [30, 40, 50, 25, 0, 0, 0, 0, 0];
        var steps = LevelUpSimulation.PredictAtAdvances(0, rates, 3, [1], 2).ToArray();
        var rows = LevelUpSimulation.CalculateTotalsAtAdvances(0, rates, levelUpCount, 3, [1], 2).ToArray();

        Assert.AreEqual(steps.Length, rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            Assert.AreEqual(i, rows[i].Advances);
            Assert.AreEqual(steps[i].GrowthSeed, rows[i].GrowthSeed);
            Assert.AreEqual(steps[i].MinimumExamPassRate, rows[i].MinimumExamPassRate);
            Assert.AreEqual(levelUpCount == 0 ? steps[i].GrowthSeed : steps[i].NextGrowthSeed, rows[i].NextGrowthSeed);
            var expected = levelUpCount == 0 ? new int[9] : steps[i].StatGains.ToArray();
            CollectionAssert.AreEqual(expected, rows[i].StatGains.ToArray());
        }
    }

    [TestMethod]
    public void AllClassesReturnTheSeedAfterAllLevelsEvenWhenStatsFinishGrowingEarly()
    {
        const int levels = 25;
        const int exams = 3;
        ImmutableArray<short> zero = [0, 0, 0, 0, 0, 0, 0, 0, 0];
        ImmutableArray<short> fast = [9900, 0, 0, 0, 0, 0, 0, 0, 0];
        var rows = LevelUpSimulation.CalculateClassTotalsAtAdvances(123456789,
            [("zero", zero), ("fast", fast)], levels, exams, [], 0);
        var expectedSeeds = LevelUpSimulation.Calculate(123456789, zero, levels + exams)
            .Skip(levels - 1).SelectMany(step => new[] { step.NextGrowthSeed, step.NextGrowthSeed }).ToArray();

        CollectionAssert.AreEqual(expectedSeeds, rows.Select(row => row.NextGrowthSeed).ToArray());
    }

    [TestMethod]
    public void TotalsRespectInitialCapsAndStopAtTheGrowthCap()
    {
        ImmutableArray<short> rates = [5000, 200, 100, 0, 0, 0, 0, 0, 0];
        var row = LevelUpSimulation.CalculateTotalsAtAdvances(0, rates, 120, 0, [1], 0).Single();

        CollectionAssert.AreEqual(new[] { 99, 0, 99, 0, 0, 0, 0, 0, 0 }, row.StatGains.ToArray());
    }
}
