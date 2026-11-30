namespace Vietlott.Core;

/// <summary>Kết quả chạy một seed.</summary>
public sealed class SeedResult
{
    public long Seed { get; init; }
    public long MissLimit { get; init; }
    /// <summary>Tổng số lần random đã thực hiện.</summary>
    public long TotalRandoms { get; init; }
    /// <summary>Số lần random ở đợt 1 (so với toàn bộ kết quả).</summary>
    public long Stage1Randoms { get; init; }
    /// <summary>Độ dài chuỗi trùng dài nhất (0 = không trùng lần nào).</summary>
    public int BestLength { get; init; }
    /// <summary>Lần random thứ mấy (1-based) bắt đầu chuỗi dài nhất (chuỗi xuất hiện sớm nhất nếu bằng độ dài).</summary>
    public long BestStartRandom { get; init; }
    /// <summary>Chỉ số 0-based của kỳ trùng đầu tiên trong chuỗi dài nhất.</summary>
    public int BestFirstIndex { get; init; }
    /// <summary>ChainCounts[L] = số chuỗi kết thúc với độ dài đúng bằng L.</summary>
    public long[] ChainCounts { get; init; } = Array.Empty<long>();

    public int BestFirstPosition => BestFirstIndex + 1;
    public int BestLastPosition => BestFirstIndex + BestLength;
}

/// <summary>
/// Thuật toán so khớp cho một seed:
/// <list type="number">
/// <item>Đợt 1: random 1 vé, tra trong toàn bộ kết quả. Trùng tại vị trí p → bắt đầu chuỗi (độ dài 1). Không trùng → +1 lần trượt.</item>
/// <item>Đợt k ≥ 2: random vé tiếp theo, chỉ so với kết quả ở vị trí kế tiếp. Trùng → chuỗi +1.
///       Không trùng → +1 lần trượt, quay lại đợt 1 (vé trượt này không được tra lại ở đợt 1).</item>
/// <item>Chuỗi chạm kết quả cuối cùng → chuỗi kết thúc (không tính là trượt), quay lại đợt 1.</item>
/// <item>Seed dừng ngay khi số lần trượt đạt <c>missLimit</c>.</item>
/// </list>
/// Vị trí tính theo thứ tự cũ → mới, vị trí 1 là kỳ cũ nhất.
/// </summary>
public static class SeedRunner
{
    public static SeedResult Run(DrawSet draws, long seed, long missLimit, CancellationToken ct = default)
    {
        if (missLimit < 1) throw new ArgumentOutOfRangeException(nameof(missLimit));
        var game = draws.Game;
        var keys = draws.Keys;
        var lookup = draws.FirstIndexByKey;
        int last = keys.Length - 1;
        var rng = new Xoshiro256StarStar(seed);
        var counts = new long[keys.Length + 1];

        long misses = 0, total = 0, stage1 = 0;
        int expected = -1;          // -1: đang ở đợt 1; ngược lại là chỉ số kỳ cần so
        int chainLen = 0, chainFirst = 0;
        long chainStart = 0;
        int bestLen = 0, bestFirst = 0;
        long bestStart = 0;

        while (misses < missLimit)
        {
            if ((total & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
            ulong key = rng.NextTicketKey(game);
            total++;
            if (expected < 0)
            {
                stage1++;
                if (lookup.TryGetValue(key, out int p))
                {
                    chainLen = 1; chainFirst = p; chainStart = total;
                    if (chainLen > bestLen) { bestLen = chainLen; bestFirst = chainFirst; bestStart = chainStart; }
                    if (p == last) { counts[1]++; expected = -1; }
                    else expected = p + 1;
                }
                else misses++;
            }
            else if (keys[expected] == key)
            {
                chainLen++;
                if (chainLen > bestLen) { bestLen = chainLen; bestFirst = chainFirst; bestStart = chainStart; }
                if (expected == last) { counts[chainLen]++; expected = -1; }
                else expected++;
            }
            else
            {
                counts[chainLen]++;
                misses++;
                expected = -1;
            }
        }

        int maxLen = Array.FindLastIndex(counts, c => c != 0);
        return new SeedResult
        {
            Seed = seed,
            MissLimit = missLimit,
            TotalRandoms = total,
            Stage1Randoms = stage1,
            BestLength = bestLen,
            BestStartRandom = bestStart,
            BestFirstIndex = bestFirst,
            ChainCounts = maxLen < 0 ? Array.Empty<long>() : counts[..(maxLen + 1)],
        };
    }

    /// <summary>Thứ tự xếp hạng: chuỗi dài hơn trước; bằng nhau thì xuất hiện sớm hơn (ít random hơn); rồi seed nhỏ hơn.</summary>
    public static int CompareRank(int lenA, long startA, long seedA, int lenB, long startB, long seedB)
    {
        int c = lenB.CompareTo(lenA);
        if (c != 0) return c;
        c = startA.CompareTo(startB);
        return c != 0 ? c : seedA.CompareTo(seedB);
    }
}
