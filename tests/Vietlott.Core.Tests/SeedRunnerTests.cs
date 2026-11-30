using Vietlott.Core;
using Xunit;

namespace Vietlott.Core.Tests;

public class SeedRunnerTests
{
    internal static int[] Decode(ulong key, out int special)
    {
        special = (int)(key >> 56);
        var list = new List<int>();
        for (int n = 1; n <= 55; n++) if ((key & (1UL << n)) != 0) list.Add(n);
        return list.ToArray();
    }

    internal static Draw MakeDraw(int id, ulong key, GameDefinition g)
    {
        var main = Decode(key, out var sp);
        return new Draw(id.ToString("00000"), new DateOnly(2025, 1, 1).AddDays(id), main, g.HasSpecial ? sp : null);
    }

    private static ulong[] FirstTickets(GameDefinition g, long seed, int n)
    {
        var r = new Xoshiro256StarStar(seed);
        return Enumerable.Range(0, n).Select(_ => r.NextTicketKey(g)).ToArray();
    }

    /// <summary>Tạo key chắc chắn không phải vé nào trong danh sách.</summary>
    private static ulong OtherKey(GameDefinition g, IEnumerable<ulong> avoid, long salt)
    {
        var set = avoid.ToHashSet();
        var r = new Xoshiro256StarStar(1_000_000 + salt);
        while (true) { var k = r.NextTicketKey(g); if (!set.Contains(k)) return k; }
    }

    [Fact]
    public void Chain_FollowsConsecutivePositions()
    {
        var g = GameDefinition.Mega645;
        var t = FirstTickets(g, 42, 3);
        // vị trí: 1=filler, 2=t0, 3=t1, 4=t2, 5=filler
        var f1 = OtherKey(g, t, 1); var f2 = OtherKey(g, t.Append(f1), 2);
        var ds = new DrawSet(g, new[] { f1, t[0], t[1], t[2], f2 }.Select((k, i) => MakeDraw(i + 1, k, g)));
        var r = SeedRunner.Run(ds, 42, missLimit: 1);
        Assert.Equal(3, r.BestLength);
        Assert.Equal(1, r.BestStartRandom);
        Assert.Equal(2, r.BestFirstPosition);
        Assert.Equal(4, r.BestLastPosition);
        // random thứ 4 khác f2 → trượt lần 1 → dừng
        Assert.Equal(4, r.TotalRandoms);
        Assert.Equal(1, r.ChainCounts[3]);
    }

    [Fact]
    public void Chain_StopsAtLastResult_WithoutCountingMiss()
    {
        var g = GameDefinition.Power655;
        var t = FirstTickets(g, 5, 4);
        var f1 = OtherKey(g, t, 3);
        // vị trí 1=f1, 2=t0, 3=t1 (cuối). Random 3 = t2 quay về đợt 1, t2 không có trong dữ liệu → trượt.
        var ds = new DrawSet(g, new[] { f1, t[0], t[1] }.Select((k, i) => MakeDraw(i + 1, k, g)));
        var r = SeedRunner.Run(ds, 5, missLimit: 1);
        Assert.Equal(2, r.BestLength);
        Assert.Equal(2, r.BestFirstPosition);
        Assert.Equal(3, r.BestLastPosition);
        Assert.Equal(3, r.TotalRandoms);
        Assert.Equal(1, r.ChainCounts[2]);
        Assert.Equal(2, r.Stage1Randoms); // random 1 và 3
    }

    [Fact]
    public void MissInChain_ResetsToStage1_AndCountsTowardX()
    {
        var g = GameDefinition.Mega645;
        var t = FirstTickets(g, 77, 6);
        // dữ liệu: t0, filler, t2 ...
        // random1=t0 khớp vị trí 1 → random2=t1 so với vị trí 2 (filler) → trượt #1, về đợt 1
        // random3=t2 khớp vị trí 3 (cuối) → chuỗi dài 1 kết thúc
        // random4=t3 không có → trượt #2 → dừng (X=2)
        var f = OtherKey(g, t, 9);
        var ds = new DrawSet(g, new[] { t[0], f, t[2] }.Select((k, i) => MakeDraw(i + 1, k, g)));
        var r = SeedRunner.Run(ds, 77, missLimit: 2);
        Assert.Equal(4, r.TotalRandoms);
        Assert.Equal(1, r.BestLength);
        Assert.Equal(1, r.BestStartRandom); // bằng độ dài → giữ chuỗi xuất hiện sớm nhất
        Assert.Equal(1, r.BestFirstPosition);
        Assert.Equal(2, r.ChainCounts[1]);
        Assert.Equal(3, r.Stage1Randoms);
    }

    [Fact]
    public void Matching_IsOrderIndependent_AndSpecialMustMatch()
    {
        var g = GameDefinition.Power655;
        var a = new Draw("00001", new DateOnly(2025, 1, 1), new[] { 5, 1, 9, 3, 7, 2 }, 10);
        var b = new Draw("00002", new DateOnly(2025, 1, 2), new[] { 1, 2, 3, 5, 7, 9 }, 10);
        var c = new Draw("00003", new DateOnly(2025, 1, 3), new[] { 1, 2, 3, 5, 7, 9 }, 11);
        Assert.Equal(a.Key, b.Key);
        Assert.NotEqual(b.Key, c.Key);
    }

    /// <summary>Cài đặt "ngây thơ" theo đặc tả để đối chiếu với bản tối ưu.</summary>
    private static (int best, long start, int first, long total) Naive(GameDefinition g, ulong[] data, long seed, long X)
    {
        var rng = new Xoshiro256StarStar(seed);
        long misses = 0, n = 0; int stage = 0, pos = -1, len = 0, best = 0, bestFirst = 0, first = 0; long start = 0, bestStart = 0;
        while (misses < X)
        {
            var k = rng.NextTicketKey(g); n++;
            if (stage == 0)
            {
                int p = Array.IndexOf(data, k);
                if (p < 0) { misses++; continue; }
                len = 1; first = p; start = n;
                if (len > best) { best = len; bestFirst = first; bestStart = start; }
                if (p == data.Length - 1) stage = 0; else { stage = 1; pos = p + 1; }
            }
            else
            {
                if (data[pos] != k) { misses++; stage = 0; continue; }
                len++;
                if (len > best) { best = len; bestFirst = first; bestStart = start; }
                if (pos == data.Length - 1) stage = 0; else pos++;
            }
        }
        return (best, bestStart, bestFirst, n);
    }

    [Fact]
    public void MatchesNaiveImplementation_OnSmallGame()
    {
        var g = new GameDefinition("tiny", "2/6", 2, 6, false); // 15 tổ hợp → chuỗi dài xuất hiện thường xuyên
        var r0 = new Xoshiro256StarStar(2024);
        var data = new List<ulong>();
        while (data.Count < 8) { var k = r0.NextTicketKey(g); if (!data.Contains(k)) data.Add(k); }
        var ds = new DrawSet(g, data.Select((k, i) => MakeDraw(i + 1, k, g)));
        for (long seed = 1; seed <= 300; seed++)
        {
            var exp = Naive(g, data.ToArray(), seed, 50);
            var got = SeedRunner.Run(ds, seed, 50);
            Assert.Equal(exp.best, got.BestLength);
            Assert.Equal(exp.start, got.BestStartRandom);
            Assert.Equal(exp.first, got.BestFirstIndex);
            Assert.Equal(exp.total, got.TotalRandoms);
        }
    }
}
