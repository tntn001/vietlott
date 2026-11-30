using Vietlott.Core;
using Xunit;

namespace Vietlott.Core.Tests;

public class PrngTests
{
    [Fact]
    public void SplitMix64_MatchesReferenceVector()
    {
        // Vector chuẩn của SplitMix64 với state = 0.
        ulong s = 0;
        Assert.Equal(0xE220A8397B1DCDAFUL, Xoshiro256StarStar.SplitMix64(ref s));
        Assert.Equal(0x6E789E6AA1B965F4UL, Xoshiro256StarStar.SplitMix64(ref s));
        Assert.Equal(0x06C45D188009454FUL, Xoshiro256StarStar.SplitMix64(ref s));
    }

    [Fact]
    public void Xoshiro256StarStar_MatchesReferenceVector()
    {
        // Vector chuẩn: state {1,2,3,4}.
        var r = Xoshiro256StarStar.FromState(1, 2, 3, 4);
        Assert.Equal(11520UL, r.NextUInt64());
        Assert.Equal(0UL, r.NextUInt64());
        Assert.Equal(1509978240UL, r.NextUInt64());
        Assert.Equal(1215971899390074240UL, r.NextUInt64());
    }

    [Fact]
    public void SameSeed_SameSequence_DifferentSeed_DifferentSequence()
    {
        var a = new Xoshiro256StarStar(123);
        var b = new Xoshiro256StarStar(123);
        var c = new Xoshiro256StarStar(124);
        bool anyDiff = false;
        for (int i = 0; i < 1000; i++)
        {
            ulong x = a.NextTicketKey(GameDefinition.Power655);
            Assert.Equal(x, b.NextTicketKey(GameDefinition.Power655));
            anyDiff |= x != c.NextTicketKey(GameDefinition.Power655);
        }
        Assert.True(anyDiff);
    }

    [Theory]
    [InlineData("mega645")]
    [InlineData("power655")]
    public void Tickets_AreValid(string code)
    {
        var g = GameDefinition.FromCode(code);
        var r = new Xoshiro256StarStar(7);
        for (int i = 0; i < 100_000; i++)
        {
            ulong key = r.NextTicketKey(g);
            ulong mask = key & ((1UL << 56) - 1);
            int special = (int)(key >> 56);
            Assert.Equal(g.MainCount, System.Numerics.BitOperations.PopCount(mask));
            Assert.Equal(0UL, mask & 1UL);                         // không có số 0
            Assert.True(mask >> (g.MaxNumber + 1) == 0);           // không vượt Max
            if (g.HasSpecial)
            {
                Assert.InRange(special, 1, g.MaxNumber);
                Assert.Equal(0UL, mask & (1UL << special));        // đặc biệt khác số chính
            }
            else Assert.Equal(0, special);
        }
    }

    [Fact]
    public void Tickets_NumberFrequencies_AreUniform_ChiSquare()
    {
        var g = GameDefinition.Mega645;
        var r = new Xoshiro256StarStar(99);
        var freq = new long[g.MaxNumber + 1];
        const int n = 300_000;
        for (int i = 0; i < n; i++)
        {
            ulong m = r.NextTicketKey(g);
            for (int k = 1; k <= g.MaxNumber; k++) if ((m & (1UL << k)) != 0) freq[k]++;
        }
        double expected = n * 6.0 / 45;
        double chi = 0;
        for (int k = 1; k <= 45; k++) chi += Math.Pow(freq[k] - expected, 2) / expected;
        // 44 bậc tự do: ngưỡng 0.1% ≈ 78.75
        Assert.True(chi < 78.75, $"chi2={chi}");
    }

    [Fact]
    public void NextBounded_IsInRange()
    {
        var r = new Xoshiro256StarStar(1);
        for (int i = 0; i < 10000; i++) Assert.InRange(r.NextBounded(55), 0u, 54u);
    }
}
