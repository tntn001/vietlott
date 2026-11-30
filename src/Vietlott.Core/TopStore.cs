using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Vietlott.Core;

/// <summary>Một dòng trong bảng top.</summary>
public sealed record TopEntry(
    int Rank, long Seed, long StartRandom, int FirstPosition, int LastPosition, int Length,
    long MissLimit, long TotalRandoms, string FoundAt);

/// <summary>
/// Lưu top N (mặc định 100) mỗi game và số liệu thống kê cộng dồn trong SQLite.
/// Mỗi seed chỉ giữ một dòng (kết quả tốt nhất). Dòng ngoài top bị xoá ngay khi ghi.
/// Dữ liệu gắn với dấu vân tay (fingerprint) của bộ kết quả; đổi dữ liệu → phải xoá top cũ.
/// </summary>
public sealed class TopStore : IDisposable
{
    public const int DefaultCapacity = 100;
    private readonly SqliteConnection _conn;
    private readonly object _lock = new();
    public int Capacity { get; }

    public TopStore(string dbPath, int capacity = DefaultCapacity)
    {
        Capacity = capacity;
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
        _conn.Open();
        Exec("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS top_results(
                game TEXT NOT NULL, seed INTEGER NOT NULL, start_random INTEGER NOT NULL,
                first_pos INTEGER NOT NULL, last_pos INTEGER NOT NULL, length INTEGER NOT NULL,
                miss_limit INTEGER NOT NULL, total_randoms INTEGER NOT NULL, found_at TEXT NOT NULL,
                PRIMARY KEY(game, seed));
            CREATE TABLE IF NOT EXISTS stats(
                game TEXT PRIMARY KEY, seeds_done INTEGER NOT NULL, total_randoms INTEGER NOT NULL,
                stage1_randoms INTEGER NOT NULL, chain_counts TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS meta(game TEXT PRIMARY KEY, data_fp TEXT NOT NULL);
            """);
    }

    private void Exec(string sql, params (string, object)[] ps)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Gắn game với fingerprint dữ liệu hiện tại. Nếu dữ liệu lưu trước đó thuộc bộ kết quả khác thì xoá top + thống kê
    /// (vì vị trí trùng không còn ý nghĩa). Trả về true nếu đã xoá.
    /// </summary>
    public bool EnsureFingerprint(string game, string fingerprint)
    {
        lock (_lock)
        {
            using var cmd = _conn.CreateCommand();
            cmd.CommandText = "SELECT data_fp FROM meta WHERE game=$g";
            cmd.Parameters.AddWithValue("$g", game);
            var old = cmd.ExecuteScalar() as string;
            bool cleared = false;
            if (old != null && old != fingerprint)
            {
                ClearUnlocked(game);
                cleared = true;
            }
            Exec("INSERT INTO meta(game, data_fp) VALUES($g,$f) ON CONFLICT(game) DO UPDATE SET data_fp=$f",
                ("$g", game), ("$f", fingerprint));
            return cleared;
        }
    }

    public void Clear(string game)
    {
        lock (_lock) ClearUnlocked(game);
    }

    private void ClearUnlocked(string game)
    {
        Exec("DELETE FROM top_results WHERE game=$g", ("$g", game));
        Exec("DELETE FROM stats WHERE game=$g", ("$g", game));
    }

    /// <summary>Ghi kết quả vào top (giữ kết quả tốt hơn nếu seed đã có), rồi xoá phần ngoài top.</summary>
    public void Submit(string game, IEnumerable<SeedResult> results)
    {
        lock (_lock)
        {
            using var tx = _conn.BeginTransaction();
            using (var cmd = _conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO top_results(game, seed, start_random, first_pos, last_pos, length, miss_limit, total_randoms, found_at)
                    VALUES($g,$s,$sr,$fp,$lp,$len,$ml,$tr,$at)
                    ON CONFLICT(game, seed) DO UPDATE SET
                        start_random=excluded.start_random, first_pos=excluded.first_pos, last_pos=excluded.last_pos,
                        length=excluded.length, miss_limit=excluded.miss_limit, total_randoms=excluded.total_randoms,
                        found_at=excluded.found_at
                    WHERE excluded.length > top_results.length
                       OR (excluded.length = top_results.length AND excluded.start_random < top_results.start_random);
                    """;
                var pg = cmd.Parameters.Add("$g", SqliteType.Text);
                var ps = cmd.Parameters.Add("$s", SqliteType.Integer);
                var psr = cmd.Parameters.Add("$sr", SqliteType.Integer);
                var pfp = cmd.Parameters.Add("$fp", SqliteType.Integer);
                var plp = cmd.Parameters.Add("$lp", SqliteType.Integer);
                var plen = cmd.Parameters.Add("$len", SqliteType.Integer);
                var pml = cmd.Parameters.Add("$ml", SqliteType.Integer);
                var ptr = cmd.Parameters.Add("$tr", SqliteType.Integer);
                var pat = cmd.Parameters.Add("$at", SqliteType.Text);
                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                foreach (var r in results.Where(r => r.BestLength > 0))
                {
                    pg.Value = game; ps.Value = r.Seed; psr.Value = r.BestStartRandom;
                    pfp.Value = r.BestFirstPosition; plp.Value = r.BestLastPosition; plen.Value = r.BestLength;
                    pml.Value = r.MissLimit; ptr.Value = r.TotalRandoms; pat.Value = now;
                    cmd.ExecuteNonQuery();
                }
            }
            using (var prune = _conn.CreateCommand())
            {
                prune.Transaction = tx;
                prune.CommandText = """
                    DELETE FROM top_results WHERE game=$g AND rowid NOT IN (
                        SELECT rowid FROM top_results WHERE game=$g
                        ORDER BY length DESC, start_random ASC, seed ASC LIMIT $n);
                    """;
                prune.Parameters.AddWithValue("$g", game);
                prune.Parameters.AddWithValue("$n", Capacity);
                prune.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public List<TopEntry> GetTop(string game)
    {
        lock (_lock)
        {
            using var cmd = _conn.CreateCommand();
            cmd.CommandText = """
                SELECT seed, start_random, first_pos, last_pos, length, miss_limit, total_randoms, found_at
                FROM top_results WHERE game=$g ORDER BY length DESC, start_random ASC, seed ASC LIMIT $n
                """;
            cmd.Parameters.AddWithValue("$g", game);
            cmd.Parameters.AddWithValue("$n", Capacity);
            using var rd = cmd.ExecuteReader();
            var list = new List<TopEntry>();
            int rank = 0;
            while (rd.Read())
                list.Add(new TopEntry(++rank, rd.GetInt64(0), rd.GetInt64(1), rd.GetInt32(2), rd.GetInt32(3),
                    rd.GetInt32(4), rd.GetInt64(5), rd.GetInt64(6), rd.GetString(7)));
            return list;
        }
    }

    public int CountRows(string game)
    {
        lock (_lock)
        {
            using var cmd = _conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM top_results WHERE game=$g";
            cmd.Parameters.AddWithValue("$g", game);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public void AddStatistics(string game, ChainStatistics delta)
    {
        lock (_lock)
        {
            var cur = GetStatisticsUnlocked(game);
            cur.Add(delta);
            Exec("""
                INSERT INTO stats(game, seeds_done, total_randoms, stage1_randoms, chain_counts) VALUES($g,$sd,$tr,$s1,$cc)
                ON CONFLICT(game) DO UPDATE SET seeds_done=$sd, total_randoms=$tr, stage1_randoms=$s1, chain_counts=$cc
                """,
                ("$g", game), ("$sd", cur.SeedsDone), ("$tr", cur.TotalRandoms), ("$s1", cur.Stage1Randoms),
                ("$cc", string.Join(",", cur.ChainCounts.Select(c => c.ToString(CultureInfo.InvariantCulture)))));
        }
    }

    public ChainStatistics GetStatistics(string game)
    {
        lock (_lock) return GetStatisticsUnlocked(game);
    }

    private ChainStatistics GetStatisticsUnlocked(string game)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT seeds_done, total_randoms, stage1_randoms, chain_counts FROM stats WHERE game=$g";
        cmd.Parameters.AddWithValue("$g", game);
        using var rd = cmd.ExecuteReader();
        if (!rd.Read()) return new ChainStatistics();
        var cc = rd.GetString(3);
        return new ChainStatistics
        {
            SeedsDone = rd.GetInt64(0), TotalRandoms = rd.GetInt64(1), Stage1Randoms = rd.GetInt64(2),
            ChainCounts = cc.Length == 0 ? Array.Empty<long>()
                : cc.Split(',').Select(s => long.Parse(s, CultureInfo.InvariantCulture)).ToArray(),
        };
    }

    public void Dispose() => _conn.Dispose();
}
