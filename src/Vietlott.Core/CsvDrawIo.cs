using System.Globalization;
using System.Text;

namespace Vietlott.Core;

/// <summary>
/// Đọc/ghi CSV kết quả.
/// Định dạng: <c>draw_id,date,n1,n2,n3,n4,n5,n6[,special]</c>; date dạng yyyy-MM-dd hoặc dd/MM/yyyy.
/// Dòng tiêu đề (bắt đầu bằng chữ) và dòng trống được bỏ qua. Dấu phân cách: dấu phẩy, chấm phẩy hoặc tab.
/// </summary>
public static class CsvDrawIo
{
    private static readonly string[] DateFormats = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy" };

    public static List<Draw> Parse(GameDefinition game, TextReader reader)
    {
        var result = new List<Draw>();
        int expected = 2 + game.MainCount + (game.HasSpecial ? 1 : 0);
        string? line;
        int lineNo = 0;
        while ((line = reader.ReadLine()) != null)
        {
            lineNo++;
            line = line.Trim().TrimStart('﻿');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (char.IsLetter(line[0])) continue; // header
            var parts = line.Split(new[] { ',', ';', '\t' }).Select(p => p.Trim()).ToArray();
            if (parts.Length != expected)
                throw new FormatException($"Dòng {lineNo}: cần {expected} cột cho {game.DisplayName}, có {parts.Length}.");
            var id = parts[0].TrimStart('#');
            if (!int.TryParse(id, out var idNum) || idNum <= 0)
                throw new FormatException($"Dòng {lineNo}: mã kỳ '{parts[0]}' không hợp lệ.");
            if (!DateOnly.TryParseExact(parts[1], DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new FormatException($"Dòng {lineNo}: ngày '{parts[1]}' không hợp lệ.");
            var nums = new int[expected - 2];
            for (int i = 0; i < nums.Length; i++)
            {
                if (!int.TryParse(parts[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out nums[i]))
                    throw new FormatException($"Dòng {lineNo}: '{parts[i + 2]}' không phải số.");
            }
            var draw = new Draw(idNum.ToString("00000"), date, nums[..game.MainCount],
                game.HasSpecial ? nums[game.MainCount] : null);
            try { DrawSet.Validate(game, draw); }
            catch (FormatException ex) { throw new FormatException($"Dòng {lineNo}: {ex.Message}"); }
            result.Add(draw);
        }
        return result;
    }

    public static List<Draw> ParseFile(GameDefinition game, string path)
    {
        using var r = new StreamReader(path, Encoding.UTF8);
        return Parse(game, r);
    }

    public static void Write(GameDefinition game, IEnumerable<Draw> draws, TextWriter w)
    {
        w.WriteLine("draw_id,date," + string.Join(",", Enumerable.Range(1, game.MainCount).Select(i => "n" + i))
                    + (game.HasSpecial ? ",special" : ""));
        foreach (var d in draws.OrderBy(d => d.DrawNumber))
        {
            w.Write(d.DrawId);
            w.Write(',');
            w.Write(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            foreach (var n in d.Main) { w.Write(','); w.Write(n.ToString(CultureInfo.InvariantCulture)); }
            if (d.Special is int s) { w.Write(','); w.Write(s.ToString(CultureInfo.InvariantCulture)); }
            w.WriteLine();
        }
    }

    /// <summary>
    /// Gộp dữ liệu mới vào dữ liệu cũ theo mã kỳ (bản mới ghi đè bản cũ cùng mã), giữ <paramref name="keepLatest"/> kỳ mới nhất.
    /// </summary>
    public static MergeResult Merge(IEnumerable<Draw> existing, IEnumerable<Draw> incoming, int keepLatest)
    {
        var map = existing.ToDictionary(d => d.DrawNumber);
        int added = 0, updated = 0, unchanged = 0;
        foreach (var d in incoming)
        {
            if (map.TryGetValue(d.DrawNumber, out var old))
            {
                if (old.Key == d.Key && old.Date == d.Date) unchanged++;
                else { map[d.DrawNumber] = d; updated++; }
            }
            else { map[d.DrawNumber] = d; added++; }
        }
        var merged = map.Values.OrderBy(d => d.DrawNumber).ToList();
        int dropped = Math.Max(0, merged.Count - keepLatest);
        return new MergeResult(merged.Skip(dropped).ToList(), added, updated, unchanged, dropped);
    }
}

public sealed record MergeResult(List<Draw> Draws, int Added, int Updated, int Unchanged, int DroppedOldest);
