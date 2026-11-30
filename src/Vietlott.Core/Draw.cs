namespace Vietlott.Core;

/// <summary>Một kỳ quay thực tế.</summary>
public sealed record Draw(string DrawId, DateOnly Date, int[] Main, int? Special)
{
    public ulong Key => GameDefinition.EncodeKey(Main, Special ?? 0);

    public string NumbersText =>
        string.Join(" ", Main.OrderBy(n => n).Select(n => n.ToString("00")))
        + (Special is int s ? $" | {s:00}" : "");

    public int DrawNumber => int.Parse(DrawId);
}

/// <summary>
/// Danh sách kỳ quay đã sắp xếp cũ → mới (vị trí 1 = cũ nhất) cùng bảng tra khoá → vị trí.
/// </summary>
public sealed class DrawSet
{
    public GameDefinition Game { get; }
    public IReadOnlyList<Draw> Draws { get; }
    public ulong[] Keys { get; }
    /// <summary>Khoá → chỉ số 0-based đầu tiên (kỳ cũ nhất) có bộ số đó.</summary>
    public IReadOnlyDictionary<ulong, int> FirstIndexByKey { get; }
    /// <summary>Số bộ số khác nhau (kỳ trùng bộ số chỉ tính một lần khi tra ở đợt 1).</summary>
    public int DistinctCount => FirstIndexByKey.Count;
    public string Fingerprint { get; }

    public DrawSet(GameDefinition game, IEnumerable<Draw> draws)
    {
        Game = game;
        var list = draws.OrderBy(d => d.DrawNumber).ToList();
        if (list.Count == 0) throw new ArgumentException("Không có kỳ quay nào.");
        foreach (var d in list) Validate(game, d);
        Draws = list;
        Keys = list.Select(d => d.Key).ToArray();
        var dict = new Dictionary<ulong, int>();
        for (int i = 0; i < Keys.Length; i++) dict.TryAdd(Keys[i], i);
        FirstIndexByKey = dict;
        Fingerprint = ComputeFingerprint(list);
    }

    public int Count => Draws.Count;

    public static void Validate(GameDefinition game, Draw d)
    {
        if (d.Main.Length != game.MainCount)
            throw new FormatException($"Kỳ {d.DrawId}: cần {game.MainCount} số chính, có {d.Main.Length}.");
        if (d.Main.Any(n => n < 1 || n > game.MaxNumber))
            throw new FormatException($"Kỳ {d.DrawId}: số ngoài dải 1..{game.MaxNumber}.");
        if (d.Main.Distinct().Count() != d.Main.Length)
            throw new FormatException($"Kỳ {d.DrawId}: số chính bị trùng.");
        if (game.HasSpecial)
        {
            if (d.Special is not int s) throw new FormatException($"Kỳ {d.DrawId}: thiếu số đặc biệt.");
            if (s < 1 || s > game.MaxNumber || d.Main.Contains(s))
                throw new FormatException($"Kỳ {d.DrawId}: số đặc biệt không hợp lệ.");
        }
        else if (d.Special is not null)
        {
            throw new FormatException($"Kỳ {d.DrawId}: {game.DisplayName} không có số đặc biệt.");
        }
    }

    private static string ComputeFingerprint(IEnumerable<Draw> draws)
    {
        var text = string.Join(";", draws.Select(d => d.DrawId + ":" + d.Key.ToString("X16")));
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash, 0, 8);
    }
}
