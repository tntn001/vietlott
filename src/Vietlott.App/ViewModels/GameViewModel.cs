using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using Microsoft.Win32;
using Vietlott.Core;

namespace Vietlott.App.ViewModels;

public sealed class GameViewModel : ObservableObject
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private const double SignificanceLevel = 0.01;

    private readonly DataRepository _repo;
    private readonly TopStore _store;
    private DrawSet _draws = null!;
    private CancellationTokenSource? _cts;

    public GameDefinition Game { get; }
    public string Title => Game.DisplayName;

    public ObservableCollection<TopRow> TopRows { get; } = new();
    public ObservableCollection<StatRowView> StatRows { get; } = new();
    public ObservableCollection<DrawRow> DrawRows { get; } = new();

    public RelayCommand RunCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand ImportCommand { get; }
    public RelayCommand ResetDataCommand { get; }
    public RelayCommand ClearResultsCommand { get; }

    public GameViewModel(GameDefinition game, DataRepository repo, TopStore store)
    {
        Game = game;
        _repo = repo;
        _store = store;
        _parallelism = Math.Max(1, Environment.ProcessorCount);
        RunCommand = new RelayCommand(() => CurrentRun = RunAsync(), () => !IsRunning);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
        ImportCommand = new RelayCommand(Import, () => !IsRunning);
        ResetDataCommand = new RelayCommand(ResetData, () => !IsRunning && _repo.HasUserData(Game));
        ClearResultsCommand = new RelayCommand(ClearResults, () => !IsRunning);
        LoadData(showClearedNotice: true);
    }

    #region Tham số

    private long _seedStart = 1;
    public long SeedStart { get => _seedStart; set => Set(ref _seedStart, value); }

    private long _seedEnd = 1000;
    public long SeedEnd { get => _seedEnd; set => Set(ref _seedEnd, value); }

    private int _parallelism;
    public int Parallelism { get => _parallelism; set => Set(ref _parallelism, value); }

    private long _missLimit = 1_000_000;
    /// <summary>X: số lần không trùng thì dừng seed.</summary>
    public long MissLimit
    {
        get => _missLimit;
        set { if (Set(ref _missLimit, value) && _draws != null) UpdateExpectationHint(); }
    }

    public int ProcessorCount => Environment.ProcessorCount;

    #endregion

    #region Trạng thái

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool IsIdle => !IsRunning;

    private double _progress;
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    private string _progressText = "Sẵn sàng.";
    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }

    private string _dataInfo = "";
    public string DataInfo { get => _dataInfo; private set => Set(ref _dataInfo, value); }

    private string _statsSummary = "";
    public string StatsSummary { get => _statsSummary; private set => Set(ref _statsSummary, value); }

    private string _verdict = "";
    public string Verdict { get => _verdict; private set => Set(ref _verdict, value); }

    private string _expectationHint = "";
    /// <summary>Gợi ý nhanh: với X hiện tại, mỗi seed kỳ vọng bao nhiêu lần trùng.</summary>
    public string ExpectationHint { get => _expectationHint; private set => Set(ref _expectationHint, value); }

    #endregion

    private void LoadData(bool showClearedNotice)
    {
        _draws = _repo.Load(Game);
        bool cleared = _store.EnsureFingerprint(Game.Code, _draws.Fingerprint);
        var first = _draws.Draws[0];
        var last = _draws.Draws[^1];
        var source = _repo.HasUserData(Game) ? "dữ liệu đã nhập" : "dữ liệu đóng gói sẵn";
        DataInfo = $"{_draws.Count} kỳ ({source}): #{first.DrawId} ngày {first.Date:dd/MM/yyyy} → #{last.DrawId} ngày {last.Date:dd/MM/yyyy}. "
                   + "Vị trí 1 = kỳ cũ nhất.";
        DrawRows.Clear();
        for (int i = 0; i < _draws.Count; i++)
        {
            var d = _draws.Draws[i];
            DrawRows.Add(new DrawRow(i + 1, d.DrawId, d.Date.ToString("dd/MM/yyyy"), d.NumbersText));
        }
        RefreshResults();
        if (cleared && showClearedNotice)
            MessageBox.Show($"Dữ liệu {Game.DisplayName} đã thay đổi so với lần chạy trước, top 100 và chỉ số thống kê cũ đã được xoá.",
                Game.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private string DrawLabel(int position)
    {
        var d = _draws.Draws[position - 1];
        return $"#{d.DrawId} ({d.Date:dd/MM/yyyy})";
    }

    private void RefreshResults(ChainStatistics? pending = null)
    {
        TopRows.Clear();
        foreach (var t in _store.GetTop(Game.Code))
        {
            bool valid = t.LastPosition <= _draws.Count;
            TopRows.Add(new TopRow(t.Rank, t.Seed, t.StartRandom, t.FirstPosition, t.LastPosition, t.Length,
                valid ? DrawLabel(t.FirstPosition) : "?", valid ? DrawLabel(t.LastPosition) : "?", t.MissLimit, t.FoundAt));
        }

        var st = _store.GetStatistics(Game.Code);
        if (pending != null) st.Add(pending);
        StatRows.Clear();
        var report = st.BuildReport(_draws);
        foreach (var r in report)
        {
            string assess = r.Observed == 0 && r.Expected < 0.5 ? "Chưa có, đúng như kỳ vọng"
                : r.PValue < SignificanceLevel ? "Cao bất thường (p < 0,01)"
                : r.Ratio < 1 && r.Expected >= 5 && ChainStatistics.PoissonUpperTail(r.Observed + 1, r.Expected) > 1 - SignificanceLevel
                    ? "Thấp hơn kỳ vọng"
                : "Phù hợp với ngẫu nhiên";
            StatRows.Add(new StatRowView(r.Length, r.Observed, FormatNumber(r.Expected),
                double.IsNaN(r.Ratio) ? "-" : r.Ratio.ToString("0.00", Vi),
                r.PValue < 1e-4 ? r.PValue.ToString("0.0E+0", Vi) : r.PValue.ToString("0.0000", Vi), assess));
        }

        StatsSummary = $"Cộng dồn: {st.SeedsDone.ToString("N0", Vi)} seed · {st.TotalRandoms.ToString("N0", Vi)} lần random · "
                       + $"{st.Stage1Randoms.ToString("N0", Vi)} lần random đợt 1 · xác suất trùng 1 vé ở đợt 1 = "
                       + $"{_draws.DistinctCount} / {Game.CombinationCount.ToString("N0", Vi)}";
        var flagged = report.Where(r => r.PValue < SignificanceLevel && r.Observed > 0).Select(r => r.Length).ToList();
        Verdict = st.SeedsDone == 0
            ? "Chưa có dữ liệu chạy."
            : flagged.Count == 0
                ? "Kết luận: số chuỗi trùng thực tế phù hợp với mức kỳ vọng của ngẫu nhiên thuần tuý (không độ dài nào có p < 0,01)."
                : $"Chú ý: độ dài ≥ {string.Join(", ", flagged)} có số chuỗi cao hơn kỳ vọng với p < 0,01. "
                  + "Vì kiểm định nhiều mức cùng lúc và đã quét rất nhiều seed, hãy xác nhận bằng cách chạy một dải seed mới hoàn toàn trước khi kết luận.";
        UpdateExpectationHint();
    }

    private void UpdateExpectationHint()
    {
        double pHit = _draws.DistinctCount / Game.CombinationCount;
        double hitsPerSeed = MissLimit * pHit; // xấp xỉ vì gần như mọi lần random đều ở đợt 1
        double chain2PerSeed = ChainStatistics.ExpectedAtLeast(_draws, MissLimit, 2);
        ExpectationHint = $"Với X = {MissLimit.ToString("N0", Vi)}: mỗi seed kỳ vọng ≈ {FormatNumber(hitsPerSeed)} lần trùng 1 kỳ, "
                          + $"≈ {FormatNumber(chain2PerSeed)} chuỗi trùng 2 kỳ liên tiếp. Tốc độ tham khảo ~20 triệu random/giây/luồng.";
    }

    private static string FormatNumber(double v) =>
        v == 0 ? "0" : v >= 0.01 ? v.ToString("#,##0.##", Vi) : v.ToString("0.00E+0", Vi);

    private bool ValidateInputs(out string error)
    {
        error = "";
        if (SeedStart < 1) error = "Seed đầu phải ≥ 1.";
        else if (SeedEnd < SeedStart) error = "Seed cuối phải ≥ seed đầu.";
        else if (Parallelism < 1 || Parallelism > 256) error = "Số seed chạy song song phải trong khoảng 1–256.";
        else if (MissLimit < 1) error = "X (số lần không trùng để dừng seed) phải ≥ 1.";
        return error.Length == 0;
    }

    private async Task RunAsync()
    {
        if (!ValidateInputs(out var err))
        {
            MessageBox.Show(err, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        IsRunning = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        long rangeStart = SeedStart, rangeEnd = SeedEnd, missLimit = MissLimit;
        int parallel = Parallelism;
        long totalSeeds = rangeEnd - rangeStart + 1;
        long chunkSize = Math.Max(parallel * 32L, 64);
        long doneBefore = 0, randomsBefore = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool finished = false;

        try
        {
            long chunkStart = rangeStart;
            while (chunkStart <= rangeEnd && !ct.IsCancellationRequested)
            {
                long chunkEnd = Math.Min(rangeEnd, chunkStart + chunkSize - 1);
                var progress = new Progress<BatchProgress>(p =>
                {
                    long done = doneBefore + p.SeedsDone;
                    long rnd = randomsBefore + p.TotalRandoms;
                    Progress = 100.0 * done / totalSeeds;
                    double rate = sw.Elapsed.TotalSeconds > 0 ? rnd / sw.Elapsed.TotalSeconds : 0;
                    ProgressText = $"Đã xong {done.ToString("N0", Vi)}/{totalSeeds.ToString("N0", Vi)} seed · "
                                   + $"{rnd.ToString("N0", Vi)} lần random · {(rate / 1e6).ToString("0.0", Vi)} triệu/giây · "
                                   + $"{sw.Elapsed:hh\\:mm\\:ss}";
                });
                var outcome = await BatchRunner.RunAsync(_draws,
                    new BatchOptions(chunkStart, chunkEnd, parallel, missLimit), progress, ct, TopStore.DefaultCapacity);

                // Lưu ngay sau mỗi cụm để không mất kết quả nếu app bị tắt.
                _store.Submit(Game.Code, outcome.Top);
                _store.AddStatistics(Game.Code, outcome.Statistics);
                doneBefore += outcome.Statistics.SeedsDone;
                randomsBefore += outcome.Statistics.TotalRandoms;
                SeedStart = outcome.ResumeFrom;
                RefreshResults();
                chunkStart = outcome.ResumeFrom;
            }
            finished = chunkStart > rangeEnd;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
        }

        if (finished)
        {
            // Gợi ý cụm kế tiếp có cùng kích thước.
            SeedStart = rangeEnd + 1;
            SeedEnd = rangeEnd + totalSeeds;
            ProgressText = $"Hoàn tất seed {rangeStart.ToString("N0", Vi)}–{rangeEnd.ToString("N0", Vi)} trong {sw.Elapsed:hh\\:mm\\:ss}. "
                           + "Đã điền sẵn cụm seed kế tiếp.";
            Progress = 100;
        }
        else
        {
            ProgressText = $"Đã dừng. Các seed từ {rangeStart.ToString("N0", Vi)} đến {(SeedStart - 1).ToString("N0", Vi)} đã chạy xong và được lưu; "
                           + $"bấm Chạy để tiếp tục từ seed {SeedStart.ToString("N0", Vi)}.";
        }
    }

    public void Stop() => _cts?.Cancel();

    /// <summary>Lượt chạy đang diễn ra (để cửa sổ chờ lưu xong trước khi thoát).</summary>
    public Task CurrentRun { get; private set; } = Task.CompletedTask;

    private void Import()
    {
        var dlg = new OpenFileDialog
        {
            Title = $"Nhập kết quả {Game.DisplayName}",
            Filter = "CSV (*.csv;*.txt)|*.csv;*.txt|Tất cả (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        var columns = "draw_id,date,n1,n2,n3,n4,n5,n6" + (Game.HasSpecial ? ",special" : "");
        var confirm = MessageBox.Show(
            $"Định dạng mỗi dòng: {columns}\nNgày dạng yyyy-MM-dd hoặc dd/MM/yyyy.\n\n"
            + $"Dữ liệu sẽ được gộp theo mã kỳ và chỉ giữ {_repo.KeepLatest} kỳ mới nhất. "
            + $"Nếu bộ kết quả thay đổi, top 100 và chỉ số thống kê của {Game.DisplayName} sẽ bị xoá vì vị trí trùng không còn đúng.\n\nTiếp tục?",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        MergeResult res;
        try { res = _repo.Import(Game, dlg.FileName); }
        catch (Exception ex)
        {
            MessageBox.Show("Không nhập được: " + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        LoadData(showClearedNotice: false);
        MessageBox.Show($"Thêm mới {res.Added} kỳ, cập nhật {res.Updated} kỳ, trùng khớp {res.Unchanged} kỳ, bỏ {res.DroppedOldest} kỳ cũ nhất.\n{DataInfo}",
            Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ResetData()
    {
        if (MessageBox.Show($"Bỏ dữ liệu đã nhập và quay về dữ liệu đóng gói sẵn của {Game.DisplayName}? Top 100 và thống kê sẽ bị xoá nếu dữ liệu khác.",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _repo.ResetToBundled(Game);
        LoadData(showClearedNotice: false);
    }

    private void ClearResults()
    {
        if (MessageBox.Show($"Xoá toàn bộ top 100 và chỉ số thống kê cộng dồn của {Game.DisplayName}?",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _store.Clear(Game.Code);
        RefreshResults();
    }
}
