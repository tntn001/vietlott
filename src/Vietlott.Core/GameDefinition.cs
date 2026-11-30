namespace Vietlott.Core;

/// <summary>
/// Mô tả một loại xổ số: chọn <see cref="MainCount"/> số khác nhau trong [1, <see cref="MaxNumber"/>],
/// có thể kèm 1 số đặc biệt (khác các số chính, cùng dải 1..MaxNumber).
/// </summary>
public sealed class GameDefinition
{
    public string Code { get; }
    public string DisplayName { get; }
    public int MainCount { get; }
    public int MaxNumber { get; }
    public bool HasSpecial { get; }

    public GameDefinition(string code, string displayName, int mainCount, int maxNumber, bool hasSpecial)
    {
        if (mainCount < 1 || maxNumber < mainCount + (hasSpecial ? 1 : 0))
            throw new ArgumentException("Tham số game không hợp lệ.");
        if (maxNumber > 55)
            throw new ArgumentException("MaxNumber tối đa 55 (giới hạn mã hoá bitmask 64-bit).");
        Code = code;
        DisplayName = displayName;
        MainCount = mainCount;
        MaxNumber = maxNumber;
        HasSpecial = hasSpecial;
    }

    public static GameDefinition Mega645 { get; } = new("mega645", "Mega 6/45", 6, 45, false);
    public static GameDefinition Power655 { get; } = new("power655", "Power 6/55", 6, 55, true);

    public static IReadOnlyList<GameDefinition> All { get; } = new[] { Mega645, Power655 };

    public static GameDefinition FromCode(string code) =>
        All.FirstOrDefault(g => g.Code == code) ?? throw new ArgumentException($"Không có game '{code}'.");

    /// <summary>Tổng số tổ hợp khả dĩ của một vé (kể cả số đặc biệt nếu có).</summary>
    public double CombinationCount
    {
        get
        {
            double c = Binomial(MaxNumber, MainCount);
            if (HasSpecial) c *= MaxNumber - MainCount;
            return c;
        }
    }

    private static double Binomial(int n, int k)
    {
        double r = 1;
        for (int i = 1; i <= k; i++) r = r * (n - k + i) / i;
        return Math.Round(r);
    }

    /// <summary>
    /// Mã hoá bộ số thành khoá 64-bit: bit n (1..55) = số chính n; bits 56..63 = số đặc biệt (0 nếu không có).
    /// Không phụ thuộc thứ tự các số chính.
    /// </summary>
    public static ulong EncodeKey(ReadOnlySpan<int> main, int special)
    {
        ulong mask = 0;
        foreach (var n in main) mask |= 1UL << n;
        return mask | ((ulong)special << 56);
    }

    public override string ToString() => DisplayName;
}
