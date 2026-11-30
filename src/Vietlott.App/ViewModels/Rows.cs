namespace Vietlott.App.ViewModels;

public sealed record TopRow(
    int Rank, long Seed, long StartRandom, int FirstPosition, int LastPosition, int Length,
    string FirstDraw, string LastDraw, long MissLimit, string FoundAt)
{
    /// <summary>Định dạng yêu cầu: seed - lần random thứ - vị trí trùng đầu - vị trí trùng cuối.</summary>
    public string Summary => $"{Seed} - {StartRandom} - {FirstPosition} - {LastPosition}";
}

public sealed record StatRowView(int Length, long Observed, string Expected, string Ratio, string PValue, string Assessment);

public sealed record DrawRow(int Position, string DrawId, string Date, string Numbers);
