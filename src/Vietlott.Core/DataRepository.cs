using System.Text;

namespace Vietlott.Core;

/// <summary>
/// Quản lý dữ liệu kết quả: mặc định dùng dữ liệu đóng gói sẵn (embedded),
/// sau khi người dùng nhập thêm thì dùng file CSV trong thư mục dữ liệu của app.
/// </summary>
public sealed class DataRepository
{
    public const int DefaultKeepLatest = 200;
    public string DataDirectory { get; }
    public int KeepLatest { get; }

    public DataRepository(string dataDirectory, int keepLatest = DefaultKeepLatest)
    {
        DataDirectory = dataDirectory;
        KeepLatest = keepLatest;
        Directory.CreateDirectory(dataDirectory);
    }

    public string UserFilePath(GameDefinition game) => Path.Combine(DataDirectory, game.Code + ".csv");

    public bool HasUserData(GameDefinition game) => File.Exists(UserFilePath(game));

    public static List<Draw> LoadBundled(GameDefinition game)
    {
        var name = $"Vietlott.Core.Data.{game.Code}.csv";
        using var s = typeof(DataRepository).Assembly.GetManifestResourceStream(name)
                      ?? throw new InvalidOperationException($"Thiếu dữ liệu đóng gói {name}.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return CsvDrawIo.Parse(game, r);
    }

    public DrawSet Load(GameDefinition game)
    {
        var draws = HasUserData(game) ? CsvDrawIo.ParseFile(game, UserFilePath(game)) : LoadBundled(game);
        var keep = draws.OrderBy(d => d.DrawNumber).ToList();
        if (keep.Count > KeepLatest) keep = keep.Skip(keep.Count - KeepLatest).ToList();
        return new DrawSet(game, keep);
    }

    /// <summary>Nhập CSV, gộp với dữ liệu hiện tại, giữ <see cref="KeepLatest"/> kỳ mới nhất và lưu lại.</summary>
    public MergeResult Import(GameDefinition game, string csvPath)
    {
        var incoming = CsvDrawIo.ParseFile(game, csvPath);
        if (incoming.Count == 0) throw new FormatException("File không có dòng dữ liệu nào.");
        var current = Load(game).Draws;
        var merged = CsvDrawIo.Merge(current, incoming, KeepLatest);
        Save(game, merged.Draws);
        return merged;
    }

    public void Save(GameDefinition game, IEnumerable<Draw> draws)
    {
        var path = UserFilePath(game);
        var tmp = path + ".tmp";
        using (var w = new StreamWriter(tmp, false, new UTF8Encoding(false)))
            CsvDrawIo.Write(game, draws, w);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Bỏ dữ liệu đã nhập, quay về dữ liệu đóng gói sẵn.</summary>
    public void ResetToBundled(GameDefinition game)
    {
        if (HasUserData(game)) File.Delete(UserFilePath(game));
    }
}
