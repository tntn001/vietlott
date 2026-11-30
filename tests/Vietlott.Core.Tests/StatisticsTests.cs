using Vietlott.Core;
using Xunit;

namespace Vietlott.Core.Tests;

public class StatisticsTests
{
    [Fact]
    public void CombinationCounts_AreCorrect()
    {
        Assert.Equal(8_145_060d, GameDefinition.Mega645.CombinationCount);
        Assert.Equal(28_989_675d * 49, GameDefinition.Power655.CombinationCount);
    }

    [Fact]
    public void ExpectedFormula_MatchesSimulation_OnSmallGame()
    {
        // Game 2/7: 21 tổ hợp, 6 kỳ khác nhau. Mô phỏng nhiều seed, so quan sát với công thức.
        var g = new GameDefinition("tiny", "2/7", 2, 7, false);
        var r0 = new Xoshiro256StarStar(11);
        var data = new List<ulong>();
        while (data.Count < 6) { var k = r0.NextTicketKey(g); if (!data.Contains(k)) data.Add(k); }
        var ds = new DrawSet(g, data.Select((k, i) => SeedRunnerTests.MakeDraw(i + 1, k, g)));
        var st = new ChainStatistics();
        for (long seed = 1; seed <= 2000; seed++) st.Add(SeedRunner.Run(ds, seed, 200));
        foreach (int k in new[] { 1, 2, 3 })
        {
            double exp = ChainStatistics.ExpectedAtLeast(ds, st.Stage1Randoms, k);
            long obs = st.ObservedAtLeast(k);
            double sd = Math.Sqrt(exp);
            Assert.True(Math.Abs(obs - exp) < 5 * sd + 1, $"k={k} obs={obs} exp={exp:F1}");
        }
    }

    [Fact]
    public void Poisson_UpperTail_KnownValues()
    {
        Assert.Equal(1.0, ChainStatistics.PoissonUpperTail(0, 3.0));
        Assert.Equal(1 - Math.Exp(-2.0), ChainStatistics.PoissonUpperTail(1, 2.0), 12);
        // P(X>=3 | λ=1) = 1 - e^-1(1 + 1 + 0.5)
        Assert.Equal(1 - Math.Exp(-1) * 2.5, ChainStatistics.PoissonUpperTail(3, 1.0), 12);
        // đuôi rất nhỏ: P(X>=1 | λ=1e-9) ≈ 1e-9
        Assert.Equal(1e-9, ChainStatistics.PoissonUpperTail(1, 1e-9), 15);
        // λ lớn, quan sát = λ → khoảng 0.5
        Assert.InRange(ChainStatistics.PoissonUpperTail(10000, 10000), 0.49, 0.51);
    }

    [Fact]
    public void Report_ContainsAtLeastThreeRows()
    {
        var ds = new DataRepository(Path.Combine(Path.GetTempPath(), "vl-test-" + Guid.NewGuid())).Load(GameDefinition.Mega645);
        var st = new ChainStatistics { Stage1Randoms = 1_000_000, ChainCounts = new long[] { 0, 30 } };
        var rows = st.BuildReport(ds);
        Assert.Equal(3, rows.Count);
        Assert.Equal(30, rows[0].Observed);
        Assert.Equal(1_000_000 * 200 / 8_145_060d, rows[0].Expected, 6);
    }
}
