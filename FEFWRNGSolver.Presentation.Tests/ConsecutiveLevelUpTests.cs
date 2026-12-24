using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FEFWRNGSolver.Presentation.Tests;

[TestClass]
public sealed class ConsecutiveLevelUpTests
{
    [TestMethod]
    public void DefaultsShowTwentyFiveLevelUpsForEveryExamCount()
    {
        var main = new MainViewModel { GrowthSeed = "075bcd15" };
        main.GrowthRates[0].Rate = "100";
        main.GrowthRates[3].Rate = "200";
        main.GrowthRates[4].Rate = "300";
        main.GrowthRates[4].Condition = StatGrowthCondition.Capped;
        main.GrowthRates[0].Condition = StatGrowthCondition.MustNotGrow;
        var model = main.Consecutive;
        Assert.AreEqual("20", model.StartLevel);
        Assert.AreEqual("45", model.EndLevel);
        Assert.AreEqual("15", model.ExamCount);
        Assert.IsTrue(model.Calculate(), model.ErrorMessage);
        CollectionAssert.AreEqual(Enumerable.Range(0, 16).ToArray(), model.Results.Select(row => row.Advances).ToArray());
        foreach (var row in model.Results)
            CollectionAssert.AreEqual(new[] { 25, 0, 0, 50, 0, 0, 0, 0, 0 }, row.StatGains.ToArray());
    }

    [TestMethod]
    public void SortingUsesNumericValuesAndExportsTheDisplayedOrder()
    {
        var main = new MainViewModel { GrowthSeed = "075bcd15", GuaranteedStatCount = "0" };
        main.GrowthRates[0].Rate = "50";
        main.GrowthRates[1].Rate = "100";
        var model = main.Consecutive;
        model.EndLevel = "21";
        model.ExamCount = "1";
        Assert.IsTrue(model.Calculate(), model.ErrorMessage);

        model.Checks.SetChecked(model.Results[0], true);
        Assert.IsNull(model.Checks.State);
        model.SortBy(0);
        const string header = "消費数,兵種,試験,HP,力,魔力,速さ,技,守備,魔防,幸運,魅力,次の成長seed,チェック";
        const string first = "0,,62%,+1,+1,0,0,0,0,0,0,0,110D0CBC,◯";
        const string second = "1,,69%,0,+1,0,0,0,0,0,0,0,411249A3,";
        Assert.AreEqual($"{header}\r\n{second}\r\n{first}\r\n", model.CreateCsv());
        model.SortBy(0);
        Assert.AreEqual($"{header}\r\n{first}\r\n{second}\r\n", model.CreateCsv());
        model.SortBy(-1);
        model.SortBy(-1);
        Assert.AreEqual(1, model.Results[0].Advances);

        main.GrowthSeed = "";
        model.StartLevel = "22";
        Assert.IsFalse(model.Calculate());
        Assert.AreEqual("指定無し_075BCD15_指定無し_Lv20-21.csv", model.CsvFileName);
        Assert.AreEqual($"{header}\r\n{second}\r\n{first}\r\n", model.CreateCsv());

        StringAssert.Contains(model.Checks.Confirmation, "チェックを解除");
        model.Checks.ToggleAll();
        Assert.IsFalse(model.Checks.State);
        Assert.IsFalse(model.Results.Any(model.Checks.IsChecked));
        StringAssert.Contains(model.Checks.Confirmation, "チェックを入れ");
        model.Checks.ToggleAll();
        Assert.IsTrue(model.Checks.State);
        Assert.IsTrue(model.Results.All(model.Checks.IsChecked));
    }

    [DataTestMethod]
    [DataRow("0", "1", "0")]
    [DataRow("46", "45", "0")]
    [DataRow("99", "100", "0")]
    [DataRow("", "45", "0")]
    [DataRow("20", "45", "-1")]
    [DataRow("20", "45", "10001")]
    public void InvalidRangesKeepTheLastCalculation(string start, string end, string exams)
    {
        var model = new MainViewModel { GrowthSeed = "00000000" }.Consecutive;
        model.EndLevel = model.StartLevel;
        model.ExamCount = "0";
        Assert.IsTrue(model.Calculate(), model.ErrorMessage);
        var previous = model.Results;
        Assert.IsTrue(previous.Single().StatGains.All(gain => gain == 0));

        (model.StartLevel, model.EndLevel, model.ExamCount) = (start, end, exams);
        Assert.IsFalse(model.Calculate());
        Assert.IsFalse(string.IsNullOrWhiteSpace(model.ErrorMessage));
        Assert.AreSame(previous, model.Results);
    }

    [TestMethod]
    public void UnitChangesAndAdoptedSeedsResetBothResultsAndUseTheSameSavedSeed()
    {
        var main = new MainViewModel();
        main.Setup.UnitId = "PID_カイ";
        main.GrowthSeed = "075bcd15";
        Assert.IsTrue(main.Consecutive.Calculate());
        main.Setup.UnitId = "";
        Assert.IsFalse(main.Consecutive.HasCalculated);
        main.Setup.UnitId = "PID_カイ";
        Assert.AreEqual("075BCD15", main.GrowthSeed);
        Assert.IsTrue(main.Calculate());
        Assert.IsTrue(main.Consecutive.Calculate());
        Assert.AreEqual(main.Results[0].MinimumExamPassRate, main.Consecutive.Results[0].MinimumExamPassRate);

        main.AdoptGrowthSeed(0);
        Assert.AreEqual("00000000", main.GrowthSeed);
        Assert.IsFalse(main.HasCalculated);
        Assert.IsFalse(main.Consecutive.HasCalculated);
        Assert.AreEqual(0, main.Consecutive.Results.Count);
    }
}
