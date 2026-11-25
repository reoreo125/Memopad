using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NSubstitute;
using Prism.Mvvm;
using Reoreo125.Memopad.Models;
using Reoreo125.Memopad.Models.Commands;
using Reoreo125.Memopad.Models.TextProcessing;
using Reoreo125.Memopad.ViewModels.Components;
using Reoreo125.Memopad.ViewModels.Windows;
using Reoreo125.Memopad.Views.Windows;
using IDialogService = Reoreo125.Memopad.Models.IDialogService;
using MemopadMenu = Reoreo125.Memopad.Views.Components.Menu;
using MemopadStatusBar = Reoreo125.Memopad.Views.Components.StatusBar;

namespace Reoreo125.Memopad.Tests.TestHelpers.Integration;

/// <summary>
/// 実サービスと実 MainWindow を組み合わせた結合テスト用のコンテキスト。
/// WPF の UI スレッド上（WpfFact）で生成・破棄することを前提とする。
/// </summary>
internal sealed class MainWindowTestContext : IDisposable
{
    private static readonly string SettingsFilePath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory,
        $"{typeof(SettingsService).Assembly.GetName().Name}.settings");

    private readonly MenuViewModel _menuViewModel;
    private readonly StatusBarViewModel _statusBarViewModel;
    private bool _disposed;

    public SettingsService SettingsService { get; }
    public TextFileService TextFileService { get; }
    public EditorService EditorService { get; }
    public IDialogService DialogService { get; }
    public MainWindowViewModel ViewModel { get; }
    public MainWindow Window { get; }
    public TextBox EditorBox { get; }
    public IExitCommand ExitCommand { get; }

    public MainWindowTestContext(bool showWindow = true)
    {
        // テスト出力先に残った設定ファイルの影響を排除する
        DeleteSettingsFile();

        SettingsService = new SettingsService();
        TextFileService = new TextFileService();
        DialogService = Substitute.For<IDialogService>();
        EditorService = new EditorService(TextFileService, SettingsService, DialogService);
        ViewModel = new MainWindowViewModel(EditorService, SettingsService);

        // MainWindow / Menu / StatusBar は XAML の AutoWireViewModel で VM を解決する。
        // テストでは Prism コンテナを使わず、ファクトリを直接登録する。
        _menuViewModel = new MenuViewModel(EditorService, SettingsService);
        _statusBarViewModel = new StatusBarViewModel(EditorService, SettingsService);
        ViewModelLocationProvider.Register<MainWindow>(() => ViewModel);
        ViewModelLocationProvider.Register<MemopadMenu>(() => _menuViewModel);
        ViewModelLocationProvider.Register<MemopadStatusBar>(() => _statusBarViewModel);

        ExitCommand = Substitute.For<IExitCommand>();

        Window = new MainWindow
        {
            ExitCommand = ExitCommand,
            ZoomCommand = new ZoomCommand { SettingsService = SettingsService },
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
        };

        if (showWindow)
        {
            // TextBox の行APIを使うため、レイアウトを確定させる
            Window.Show();
            Window.UpdateLayout();
        }
        else
        {
            Window.Measure(new Size(900, 600));
            Window.Arrange(new Rect(0, 0, 900, 600));
            Window.UpdateLayout();
        }

        EditorBox = Window.FindName("EditorBox") as TextBox
            ?? throw new InvalidOperationException("MainWindow の EditorBox が見つかりません。");
    }

    /// <summary>
    /// バインディングや Dispatcher キューに積まれた処理を反映させる。
    /// </summary>
    public void FlushDispatcher()
    {
        Window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (Window.IsVisible)
        {
            Window.Hide();
        }

        // MainWindow_Closing は e.Cancel = true を設定して ExitCommand に委譲するため、
        // テスト終了時はハンドラーを外してから閉じる。
        DetachClosingHandler();
        Window.Close();

        Window.Dispose();
        ViewModel.Dispose();
        _statusBarViewModel.Dispose();
        EditorService.Dispose();
        SettingsService.Dispose();

        DeleteSettingsFile();
    }

    private void DetachClosingHandler()
    {
        var method = typeof(MainWindow).GetMethod(
            "MainWindow_Closing",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (method is null) return;

        var handler = (CancelEventHandler)Delegate.CreateDelegate(
            typeof(CancelEventHandler),
            Window,
            method);
        Window.Closing -= handler;
    }

    private static void DeleteSettingsFile()
    {
        if (File.Exists(SettingsFilePath))
        {
            File.Delete(SettingsFilePath);
        }
    }
}
