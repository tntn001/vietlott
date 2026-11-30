using System.IO;

namespace Vietlott.App;

/// <summary>Thư mục lưu dữ liệu người dùng: %LocalAppData%\VietlottSeedLab.</summary>
public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VietlottSeedLab");

    public static string DataDirectory => Path.Combine(Root, "data");
    public static string DatabasePath => Path.Combine(Root, "results.db");
}
