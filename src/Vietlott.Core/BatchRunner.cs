namespace Vietlott.Core;

public sealed record BatchOptions(long SeedStart, long SeedEnd, int Parallelism, long MissLimit);

public sealed record BatchProgress(long SeedsDone, long SeedsTotal, long TotalRandoms, TimeSpan Elapsed);

public sealed class BatchOutcome
{
    public required BatchOptions Options { get; init; }
    public required ChainStatistics Statistics { get; init; }
    /// <summary>Tối đa <c>keepTop</c> kết quả tốt nhất của lượt chạy (chỉ seed có trùng ít nhất 1 lần).</summary>
    public required IReadOnlyList<SeedResult> Top { get; init; }
    public bool Cancelled { get; init; }
    /// <summary>Mọi seed &lt; giá trị này trong dải đã chạy xong; dùng để chạy tiếp sau khi dừng.</summary>
    public long ResumeFrom { get; init; }
    public TimeSpan Elapsed { get; init; }
}

/// <summary>
/// Chạy song song một dải seed. Seed được cấp phát tăng dần để có thể chạy tiếp khi dừng giữa chừng.
/// Kết quả từng seed được giữ trong bộ nhớ đến hết lượt, nên bên gọi nên chia dải lớn thành nhiều cụm nhỏ
/// (UI chia cụm và lưu sau mỗi cụm).
/// </summary>
public static class BatchRunner
{
    public static Task<BatchOutcome> RunAsync(DrawSet draws, BatchOptions opt, IProgress<BatchProgress>? progress,
        CancellationToken ct, int keepTop = 100)
    {
        if (opt.SeedEnd < opt.SeedStart) throw new ArgumentException("Seed cuối phải ≥ seed đầu.");
        if (opt.Parallelism < 1) throw new ArgumentException("Số seed chạy song song phải ≥ 1.");
        if (opt.MissLimit < 1) throw new ArgumentException("X (số lần trượt) phải ≥ 1.");
        return Task.Run(() => Run(draws, opt, progress, ct, keepTop));
    }

    private static BatchOutcome Run(DrawSet draws, BatchOptions opt, IProgress<BatchProgress>? progress,
        CancellationToken ct, int keepTop)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long next = opt.SeedStart - 1;
        long seedsDone = 0, randoms = 0;
        long total = opt.SeedEnd - opt.SeedStart + 1;
        int workers = (int)Math.Min(opt.Parallelism, total);
        var inProgress = new long[workers];
        Array.Fill(inProgress, long.MaxValue);
        var results = new List<SeedResult>[workers];

        void Worker(int w)
        {
            var mine = new List<SeedResult>();
            results[w] = mine;
            while (!ct.IsCancellationRequested)
            {
                long seed = Interlocked.Increment(ref next);
                if (seed > opt.SeedEnd) break;
                Volatile.Write(ref inProgress[w], seed);
                SeedResult r;
                try { r = SeedRunner.Run(draws, seed, opt.MissLimit, ct); }
                catch (OperationCanceledException) { return; } // seed dở dang: giữ inProgress để tính ResumeFrom
                mine.Add(r);
                Volatile.Write(ref inProgress[w], long.MaxValue);
                Interlocked.Increment(ref seedsDone);
                Interlocked.Add(ref randoms, r.TotalRandoms);
            }
        }

        var tasks = Enumerable.Range(0, workers)
            .Select(w => Task.Factory.StartNew(() => Worker(w), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToArray();

        while (!Task.WaitAll(tasks, 250))
            progress?.Report(new BatchProgress(Interlocked.Read(ref seedsDone), total, Interlocked.Read(ref randoms), sw.Elapsed));
        progress?.Report(new BatchProgress(seedsDone, total, randoms, sw.Elapsed));

        bool cancelled = seedsDone < total;
        long resume = cancelled
            ? Math.Min(inProgress.Min(), Math.Min(next, opt.SeedEnd) + 1)
            : opt.SeedEnd + 1;

        // Chỉ ghi nhận các seed < ResumeFrom (đã chạy xong liền mạch) để khi chạy tiếp không bị tính lặp.
        var stats = new ChainStatistics();
        var top = new List<SeedResult>();
        foreach (var r in results.Where(l => l != null).SelectMany(l => l).Where(r => r.Seed < resume).OrderBy(r => r.Seed))
        {
            stats.Add(r);
            if (r.BestLength > 0) InsertTop(top, r, keepTop);
        }

        return new BatchOutcome
        {
            Options = opt, Statistics = stats, Top = top, Cancelled = cancelled,
            ResumeFrom = resume, Elapsed = sw.Elapsed,
        };
    }

    internal static void InsertTop(List<SeedResult> top, SeedResult r, int keep)
    {
        int idx = top.FindIndex(t => SeedRunner.CompareRank(r.BestLength, r.BestStartRandom, r.Seed,
            t.BestLength, t.BestStartRandom, t.Seed) < 0);
        if (idx < 0) { if (top.Count < keep) top.Add(r); return; }
        top.Insert(idx, r);
        if (top.Count > keep) top.RemoveAt(top.Count - 1);
    }
}
