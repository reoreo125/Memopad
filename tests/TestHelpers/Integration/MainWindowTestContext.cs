using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text;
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
    public string TempDirectory { get; }

    // MainWindow / Menu の XAML がバインドする実コマンド。
    // Prism の [Dependency] 注入と同じ依存関係を手動で設定する。
    public NewTextFileCommand NewTextFileCommand { get; }
    public OpenTextFileCommand OpenTextFileCommand { get; }
    public SaveTextFileCommand SaveTextFileCommand { get; }
    public SaveAsTextFileCommand SaveAsTextFileCommand { get; }
    public FindNextCommand FindNextCommand { get; }
    public FindPrevCommand FindPrevCommand { get; }
    public ReplaceNextCommand ReplaceNextCommand { get; }
    public ReplaceAllCommand ReplaceAllCommand { get; }
    public ToggleWordWrapCommand ToggleWordWrapCommand { get; }
    public ToggleStatusBarCommand ToggleStatusBarCommand { get; }
    public ZoomCommand ZoomCommand { get; }
    public UndoCommand UndoCommand { get; }
    public RedoCommand RedoCommand { get; }
    public DeleteCommand DeleteCommand { get; }
    public SelectAllCommand SelectAllCommand { get; }
    public InsertDateTimeCommand InsertDateTimeCommand { get; }

    public MainWindowTestContext(bool showWindow = true)
    {
        EnsureUsableApplication();

        // テスト出力先に残った設定ファイルの影響を排除する
        DeleteSettingsFile();

        TempDirectory = Path.Combine(
            Path.GetTempPath(),
            "MemopadIntegrationTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempDirectory);

        SettingsService = new SettingsService();
        TextFileService = new TextFileService();
        DialogService = Substitute.For<IDialogService>();
        EditorService = new EditorService(TextFileService, SettingsService, DialogService);
        ViewModel = new MainWindowViewModel(EditorService, SettingsService);

        _menuViewModel = new MenuViewModel(EditorService, SettingsService);
        _statusBarViewModel = new StatusBarViewModel(EditorService, SettingsService);

        ExitCommand = Substitute.For<IExitCommand>();

        // コマンドは DataContext のバインディング解決より前に設定する。
        // [Dependency] プロパティは変更通知を持たないため、Window 生成後に
        // 設定すると XAML の Command バインディングへ反映されない。
        SaveAsTextFileCommand = new SaveAsTextFileCommand
        {
            EditorService = EditorService,
            DialogService = DialogService,
        };
        SaveTextFileCommand = new SaveTextFileCommand
        {
            EditorService = EditorService,
            DialogService = DialogService,
            SaveAsTextFileCommand = SaveAsTextFileCommand,
        };
        NewTextFileCommand = new NewTextFileCommand
        {
            EditorService = EditorService,
            DialogService = DialogService,
            SaveTextFileCommand = SaveTextFileCommand,
        };
        OpenTextFileCommand = new OpenTextFileCommand
        {
            EditorService = EditorService,
            TextFileService = TextFileService,
            MemopadDialogService = DialogService,
            SettingsService = SettingsService,
        };
        FindNextCommand = new FindNextCommand
        {
            DialogService = DialogService,
            EditorService = EditorService,
        };
        FindPrevCommand = new FindPrevCommand
        {
            DialogService = DialogService,
            EditorService = EditorService,
        };
        ReplaceNextCommand = new ReplaceNextCommand
        {
            DialogService = DialogService,
            EditorService = EditorService,
        };
        ReplaceAllCommand = new ReplaceAllCommand
        {
            DialogService = DialogService,
            EditorService = EditorService,
        };
        ToggleWordWrapCommand = new ToggleWordWrapCommand
        {
            SettingsService = SettingsService,
        };
        ToggleStatusBarCommand = new ToggleStatusBarCommand
        {
            SettingsService = SettingsService,
        };
        ZoomCommand = new ZoomCommand
        {
            SettingsService = SettingsService,
        };
        UndoCommand = new UndoCommand { EditorService = EditorService };
        RedoCommand = new RedoCommand { EditorService = EditorService };
        DeleteCommand = new DeleteCommand { EditorService = EditorService };
        SelectAllCommand = new SelectAllCommand { EditorService = EditorService };
        InsertDateTimeCommand = new InsertDateTimeCommand { EditorService = EditorService };

        WireViewModelCommands();
        WireMenuCommands();

        // MainWindow / Menu / StatusBar は XAML の AutoWireViewModel で VM を解決する。
        // テストでは Prism コンテナを使わず、ファクトリを直接登録する。
        ViewModelLocationProvider.Register<MainWindow>(() => ViewModel);
        ViewModelLocationProvider.Register<MemopadMenu>(() => _menuViewModel);
        ViewModelLocationProvider.Register<MemopadStatusBar>(() => _statusBarViewModel);

        Window = new MainWindow
        {
            ExitCommand = ExitCommand,
            ZoomCommand = ZoomCommand,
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

    private void WireViewModelCommands()
    {
        ViewModel.NewTextFileCommand = NewTextFileCommand;
        ViewModel.OpenTextFileCommand = OpenTextFileCommand;
        ViewModel.SaveTextFileCommand = SaveTextFileCommand;
        ViewModel.SaveAsTextFileCommand = SaveAsTextFileCommand;
        ViewModel.FindNextCommand = FindNextCommand;
        ViewModel.FindPrevCommand = FindPrevCommand;
        ViewModel.ZoomCommand = ZoomCommand;
        ViewModel.UndoCommand = UndoCommand;
        ViewModel.DeleteCommand = DeleteCommand;
        ViewModel.SelectAllCommand = SelectAllCommand;
        ViewModel.InsertDateTimeCommand = InsertDateTimeCommand;
        ViewModel.ExitCommand = ExitCommand;
    }

    private void WireMenuCommands()
    {
        _menuViewModel.NewTextFileCommand = NewTextFileCommand;
        _menuViewModel.OpenTextFileCommand = OpenTextFileCommand;
        _menuViewModel.SaveTextFileCommand = SaveTextFileCommand;
        _menuViewModel.SaveAsTextFileCommand = SaveAsTextFileCommand;
        _menuViewModel.FindNextCommand = FindNextCommand;
        _menuViewModel.FindPrevCommand = FindPrevCommand;
        _menuViewModel.ToggleWordWrapCommand = ToggleWordWrapCommand;
        _menuViewModel.ToggleStatusBarCommand = ToggleStatusBarCommand;
        _menuViewModel.ZoomCommand = ZoomCommand;
        _menuViewModel.UndoCommand = UndoCommand;
        _menuViewModel.RedoCommand = RedoCommand;
        _menuViewModel.DeleteCommand = DeleteCommand;
        _menuViewModel.SelectAllCommand = SelectAllCommand;
        _menuViewModel.InsertDateTimeCommand = InsertDateTimeCommand;
        _menuViewModel.ApplicationExitCommand = ExitCommand;
    }

    /// <summary>
    /// バインディングや Dispatcher キューに積まれた処理を反映させる。
    /// </summary>
    public void FlushDispatcher()
    {
        Window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
    }

    /// <summary>
    /// テキストを UI・ViewModel・Document の全層へ即時反映する。
    /// 入力経路を経由せずテストの初期状態を整えるためのセットアップ用ヘルパー。
    /// </summary>
    public void SetEditorText(string text)
    {
        EditorBox.Text = text;
        EditorBox.CaretIndex = 0;
        EditorBox.SelectionLength = 0;
        ViewModel.Text.Value = text;
        EditorService.Document.Text.Value = text;
        FlushDispatcher();
    }

    /// <summary>
    /// 検索・置換条件を Document に設定する。
    /// </summary>
    public void SetSearch(
        string searchText,
        string replaceText = "",
        bool matchCase = false,
        bool wrapAround = false)
    {
        EditorService.Document.SearchText.Value = searchText;
        EditorService.Document.ReplaceText.Value = replaceText;
        EditorService.Document.MatchCase.Value = matchCase;
        EditorService.Document.WrapAround.Value = wrapAround;
    }

    /// <summary>
    /// テスト用ファイルを実 TextFileService で作成する。
    /// </summary>
    public string CreateTextFile(
        string fileName,
        string content,
        Encoding encoding,
        bool hasBom,
        LineEnding lineEnding)
    {
        var path = Path.Combine(TempDirectory, fileName);
        var result = TextFileService.Save(path, content, encoding, hasBom, lineEnding);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"テスト用ファイルを作成できませんでした: {path}");
        }

        return path;
    }

    /// <summary>
    /// OpenFileDialog の代わりに指定パスを返すよう偽ダイアログを設定する。
    /// </summary>
    public void SetupOpenFile(string path)
    {
        var result = new DialogResult(ButtonResult.OK);
        result.Parameters.Add("filename", path);
        DialogService.ShowOpenFile(Arg.Any<string>()).Returns(result);
    }

    /// <summary>
    /// SaveFileDialog の代わりに指定パスを返すよう偽ダイアログを設定する。
    /// </summary>
    public void SetupSaveFile(string path)
    {
        var result = new DialogResult(ButtonResult.OK);
        result.Parameters.Add("filename", path);
        DialogService.ShowSaveFile().Returns(result);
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

        try
        {
            if (Directory.Exists(TempDirectory))
            {
                Directory.Delete(TempDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // テスト結果に影響しない後片付けの失敗は無視する
        }
        catch (UnauthorizedAccessException)
        {
            // 同上
        }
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

    /// <summary>
    /// 他のテストが別スレッドで生成した Application や、Shutdown 済みで
    /// ディスパッチャが稼働していない Application が残っていると、Window.Show() が
    /// ウィンドウを実際に表示できずビジュアルツリーが構築されない。
    /// WPF は 1 AppDomain に 1 Application しか生成できないため、使用不能な場合は
    /// 静的な Application 状態をリセットし、Application なしで Window を表示する。
    /// （Window は Application なしでも表示できる）
    /// </summary>
    private static void EnsureUsableApplication()
    {
        var application = Application.Current;
        if (application is null) return;

        var isShuttingDown = (bool?)typeof(Application)
            .GetProperty("IsShuttingDown", BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null) ?? false;

        if (application.Dispatcher.CheckAccess() && !isShuttingDown) return;

        var type = typeof(Application);
        type.GetField("_appInstance", BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, null);
        type.GetField("_appCreatedInThisAppDomain", BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, false);
        type.GetField("_isShuttingDown", BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, false);
    }

    private static void DeleteSettingsFile()
    {
        if (File.Exists(SettingsFilePath))
        {
            File.Delete(SettingsFilePath);
        }
    }
}
