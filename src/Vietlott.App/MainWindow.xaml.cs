using System.ComponentModel;
using System.Windows;
using Vietlott.App.ViewModels;

namespace Vietlott.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
    }

    private bool _closingAfterStop;

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_vm.AnyRunning && !_closingAfterStop)
        {
            e.Cancel = true;
            var r = MessageBox.Show("Đang chạy. Dừng và thoát? Kết quả của các seed đã chạy xong sẽ được lưu.",
                "Thoát", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            IsEnabled = false;
            await _vm.StopAllAsync();
            _closingAfterStop = true;
            Close();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.Dispose();
        base.OnClosed(e);
    }
}
