namespace Vietlott.Core;

/// <summary>Số liệu cộng dồn để so sánh với kỳ vọng ngẫu nhiên.</summary>
public sealed class ChainStatistics
{
    public long SeedsDone { get; set; }
    public long TotalRandoms { get; set; }
    public long Stage1Randoms { get; set; }
    /// <summary>ChainCounts[L] = số chuỗi có độ dài đúng bằng L.</summary>
    public long[] ChainCounts { get; set; } = Array.Empty<long>();

    public void Add(SeedResult r)
    {
        SeedsDone++;
        TotalRandoms += r.TotalRandoms;
        Stage1Randoms += r.Stage1Randoms;
        AddCounts(r.ChainCounts);
    }

    public void Add(ChainStatistics other)
    {
        SeedsDone += other.SeedsDone;
        TotalRandoms += other.TotalRandoms;
        Stage1Randoms += other.Stage1Randoms;
        AddCounts(other.ChainCounts);
    }

    private void AddCounts(long[] c)
    {
        if (c.Length > ChainCounts.Length)
        {
            var n = new long[c.Length];
            ChainCounts.CopyTo(n, 0);
            ChainCounts = n;
        }
        for (int i = 0; i < c.Length; i++) ChainCounts[i] += c[i];
    }

    public ChainStatistics Clone() => new()
    {
        SeedsDone = SeedsDone, TotalRandoms = TotalRandoms, Stage1Randoms = Stage1Randoms,
        ChainCounts = (long[])ChainCounts.Clone(),
    };

    /// <summary>Số chuỗi có độ dài ≥ k.</summary>
    public long ObservedAtLeast(int k)
    {
        long s = 0;
        for (int i = Math.Max(k, 1); i < ChainCounts.Length; i++) s += ChainCounts[i];
        return s;
    }

    /// <summary>
    /// Kỳ vọng số chuỗi độ dài ≥ k nếu PRNG hoàn toàn ngẫu nhiên và không có quy luật nào:
    /// E_k = N1 · A_k / C^k, trong đó N1 = số lần random đợt 1, C = số tổ hợp khả dĩ,
    /// A_k = số bộ số khác nhau có vị trí đầu tiên còn đủ (k−1) kỳ phía sau.
    /// </summary>
    public static double ExpectedAtLeast(DrawSet draws, long stage1Randoms, int k)
    {
        if (k < 1) throw new ArgumentOutOfRangeException(nameof(k));
        int maxIndex = draws.Count - k; // chỉ số 0-based lớn nhất còn đủ k-1 kỳ sau
        if (maxIndex < 0) return 0;
        int a = draws.FirstIndexByKey.Values.Count(i => i <= maxIndex);
        double c = draws.Game.CombinationCount;
        return stage1Randoms * (a / c) * Math.Pow(1.0 / c, k - 1);
    }

    public IReadOnlyList<StatRow> BuildReport(DrawSet draws, int minRows = 3)
    {
        int maxObserved = Array.FindLastIndex(ChainCounts, c => c != 0);
        int rows = Math.Min(draws.Count, Math.Max(minRows, maxObserved + 1));
        var list = new List<StatRow>();
        for (int k = 1; k <= rows; k++)
        {
            long obs = ObservedAtLeast(k);
            double exp = ExpectedAtLeast(draws, Stage1Randoms, k);
            list.Add(new StatRow(k, obs, exp, exp > 0 ? obs / exp : double.NaN, PoissonUpperTail(obs, exp)));
        }
        return list;
    }

    /// <summary>P(X ≥ obs) với X ~ Poisson(lambda).</summary>
    public static double PoissonUpperTail(long obs, double lambda)
    {
        if (obs <= 0) return 1.0;
        if (lambda <= 0) return 0.0;
        double logTerm(long i) => -lambda + i * Math.Log(lambda) - LogFactorial(i);
        if (obs > lambda)
        {
            // cộng trực tiếp đuôi trên
            double sum = 0;
            for (long i = obs; i < obs + 100000; i++)
            {
                double t = Math.Exp(logTerm(i));
                sum += t;
                if (t < sum * 1e-17) break;
            }
            return Math.Min(1.0, sum);
        }
        // 1 - đuôi dưới
        double lower = 0;
        for (long i = 0; i < obs; i++) lower += Math.Exp(logTerm(i));
        return Math.Clamp(1.0 - lower, 0.0, 1.0);
    }

    private static double LogFactorial(long n)
    {
        if (n < 2) return 0;
        if (n < 256)
        {
            double s = 0;
            for (long i = 2; i <= n; i++) s += Math.Log(i);
            return s;
        }
        // Stirling
        double x = n;
        return x * Math.Log(x) - x + 0.5 * Math.Log(2 * Math.PI * x) + 1.0 / (12 * x) - 1.0 / (360 * x * x * x);
    }
}

/// <summary>Một dòng của bảng so sánh thực tế / kỳ vọng.</summary>
/// <param name="Length">k: độ dài chuỗi tối thiểu.</param>
/// <param name="Observed">Số chuỗi thực tế có độ dài ≥ k.</param>
/// <param name="Expected">Số chuỗi kỳ vọng nếu hoàn toàn ngẫu nhiên.</param>
/// <param name="Ratio">Observed / Expected.</param>
/// <param name="PValue">P(≥ Observed) theo Poisson(Expected). Nhỏ (&lt; 0.01) mới đáng chú ý.</param>
public sealed record StatRow(int Length, long Observed, double Expected, double Ratio, double PValue);
