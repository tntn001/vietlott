using Vietlott.Core;

namespace Vietlott.App.ViewModels;

public sealed class MainViewModel : IDisposable
{
    private readonly TopStore _store;
    public IReadOnlyList<GameViewModel> Games { get; }
    public string StorageInfo { get; }

    public MainViewModel()
    {
        var repo = new DataRepository(AppPaths.DataDirectory);
        _store = new TopStore(AppPaths.DatabasePath);
        Games = GameDefinition.All.Select(g => new GameViewModel(g, repo, _store)).ToList();
        StorageInfo = $"Dữ liệu lưu tại: {AppPaths.Root}";
    }

    public bool AnyRunning => Games.Any(g => g.IsRunning);

    /// <summary>Dừng mọi lượt chạy và chờ chúng lưu kết quả xong.</summary>
    public Task StopAllAsync()
    {
        foreach (var g in Games) g.Stop();
        return Task.WhenAll(Games.Select(g => g.CurrentRun));
    }

    public void Dispose() => _store.Dispose();
}
