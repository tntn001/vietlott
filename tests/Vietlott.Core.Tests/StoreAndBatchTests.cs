using Vietlott.Core;
using Xunit;

namespace Vietlott.Core.Tests;

public class StoreAndBatchTests
{
    private static string TempDb() => Path.Combine(Path.GetTempPath(), "vl-test-" + Guid.NewGuid(), "t.db");

    private static SeedResult R(long seed, int len, long start, int first = 0) => new()
    {
        Seed = seed, MissLimit = 10, TotalRandoms = 100, BestLength = len, BestStartRandom = start, BestFirstIndex = first,
    };

    [Fact]
    public void Store_KeepsOnlyTopN_RankedCorrectly()
    {
        using var s = new TopStore(TempDb(), capacity: 5);
        s.Submit("mega645", Enumerable.Range(1, 20).Select(i => R(i, 1, 1000 - i)));
        s.Submit("mega645", new[] { R(100, 2, 5000) , R(101, 0, 0) });
        var top = s.GetTop("mega645");
        Assert.Equal(5, top.Count);
        Assert.Equal(5, s.CountRows("mega645"));
        Assert.Equal(100, top[0].Seed);          // dài hơn đứng đầu
        Assert.Equal(new long[] { 20, 19, 18, 17 }, top.Skip(1).Select(t => t.Seed)); // cùng độ dài: start nhỏ hơn trước
        Assert.Empty(s.GetTop("power655"));      // bảng riêng từng game
    }

    [Fact]
    public void Store_KeepsBetterResultForSameSeed()
    {
        using var s = new TopStore(TempDb());
        s.Submit("mega645", new[] { R(7, 2, 100) });
        s.Submit("mega645", new[] { R(7, 1, 5) });
        Assert.Equal(2, s.GetTop("mega645").Single().Length);
        s.Submit("mega645", new[] { R(7, 2, 50) });
        Assert.Equal(50, s.GetTop("mega645").Single().StartRandom);
    }

    [Fact]
    public void Store_FingerprintChange_ClearsGame()
    {
        var db = TempDb();
        using var s = new TopStore(db);
        Assert.False(s.EnsureFingerprint("mega645", "A"));
        s.Submit("mega645", new[] { R(1, 1, 1) });
        s.AddStatistics("mega645", new ChainStatistics { SeedsDone = 1, Stage1Randoms = 10, ChainCounts = new long[] { 0, 1 } });
        Assert.False(s.EnsureFingerprint("mega645", "A"));
        Assert.Single(s.GetTop("mega645"));
        Assert.True(s.EnsureFingerprint("mega645", "B"));
        Assert.Empty(s.GetTop("mega645"));
        Assert.Equal(0, s.GetStatistics("mega645").SeedsDone);
    }

    [Fact]
    public void Store_Statistics_Accumulate()
    {
        using var s = new TopStore(TempDb());
        s.AddStatistics("power655", new ChainStatistics { SeedsDone = 2, TotalRandoms = 50, Stage1Randoms = 40, ChainCounts = new long[] { 0, 3 } });
        s.AddStatistics("power655", new ChainStatistics { SeedsDone = 1, TotalRandoms = 5, Stage1Randoms = 4, ChainCounts = new long[] { 0, 1, 1 } });
        var st = s.GetStatistics("power655");
        Assert.Equal(3, st.SeedsDone);
        Assert.Equal(44, st.Stage1Randoms);
        Assert.Equal(new long[] { 0, 4, 1 }, st.ChainCounts);
    }

    [Fact]
    public async Task Batch_EqualsSerialRuns()
    {
        var g = new GameDefinition("tiny", "2/6", 2, 6, false);
        var r0 = new Xoshiro256StarStar(3);
        var data = new List<ulong>();
        while (data.Count < 6) { var k = r0.NextTicketKey(g); if (!data.Contains(k)) data.Add(k); }
        var ds = new DrawSet(g, data.Select((k, i) => SeedRunnerTests.MakeDraw(i + 1, k, g)));

        var outcome = await BatchRunner.RunAsync(ds, new BatchOptions(1, 500, 4, 30), null, CancellationToken.None, keepTop: 10);
        var serial = Enumerable.Range(1, 500).Select(s => SeedRunner.Run(ds, s, 30)).ToList();
        var st = new ChainStatistics();
        serial.ForEach(st.Add);
        Assert.Equal(st.TotalRandoms, outcome.Statistics.TotalRandoms);
        Assert.Equal(st.Stage1Randoms, outcome.Statistics.Stage1Randoms);
        Assert.Equal(st.ChainCounts, outcome.Statistics.ChainCounts);
        Assert.Equal(500, outcome.Statistics.SeedsDone);
        Assert.False(outcome.Cancelled);
        Assert.Equal(501, outcome.ResumeFrom);

        var expectedTop = serial.Where(r => r.BestLength > 0)
            .OrderByDescending(r => r.BestLength).ThenBy(r => r.BestStartRandom).ThenBy(r => r.Seed)
            .Take(10).Select(r => r.Seed);
        Assert.Equal(expectedTop, outcome.Top.Select(r => r.Seed));
    }

    [Fact]
    public async Task Batch_Cancel_ReportsResumePoint()
    {
        var ds = new DataRepository(Path.GetDirectoryName(TempDb())!).Load(GameDefinition.Mega645);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var outcome = await BatchRunner.RunAsync(ds, new BatchOptions(1, 1_000_000, 2, 1_000_000), null, cts.Token);
        Assert.True(outcome.Cancelled);
        Assert.InRange(outcome.ResumeFrom, 1, 1_000_000);
        // chỉ seed < ResumeFrom được tính, và tất cả chúng đều đã chạy xong
        Assert.Equal(outcome.ResumeFrom - 1, outcome.Statistics.SeedsDone);
    }
}
