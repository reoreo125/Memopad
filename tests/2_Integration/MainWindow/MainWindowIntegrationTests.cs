using System.Text;
using System.Windows;
using NSubstitute;
using Reoreo125.Memopad.Models;
using Reoreo125.Memopad.Models.Commands;
using Reoreo125.Memopad.Models.TextProcessing;
using Reoreo125.Memopad.Tests.TestHelpers.Integration;

namespace Reoreo125.Memopad.Tests.Integration;

/// <summary>
/// Phase 2: 実 MainWindow + 実 TextBox + 実サービス/実コマンドで、
/// MainWindow.xaml.cs のイベントハンドラーと要求ストリームを検証する。
/// </summary>
[Trait("Category", "Integration")]
public class MainWindowIntegrationTests
{
    [WpfFact(DisplayName = "【正常系】OpenTextFileCommand:選択したファイルがEditorBoxへ反映され、キャレットとUndoが初期化されること")]
    public void OpenTextFileCommand_ShouldLoadFileIntoEditor()
    {
        using var context = new MainWindowTestContext();
        var path = context.CreateTextFile(
            "open.txt",
            "line1\r\nline2",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            hasBom: false,
            LineEnding.CRLF);

        // ロード前に Undo 履歴を作っておく
        context.EditorBox.AppendText("temporary");
        context.EditorBox.CaretIndex = 3;
        context.FlushDispatcher();

        // 未保存確認を経由せずロード処理自体を検証するため、保存済み状態にする
        context.EditorService.Document.BaseText.Value = "temporary";

        context.SetupOpenFile(path);
        context.OpenTextFileCommand.Execute(null);
        context.FlushDispatcher();

        Assert.Equal("line1\r\nline2", context.EditorBox.Text);
        Assert.Equal(0, context.EditorBox.CaretIndex);
        Assert.False(context.EditorBox.CanUndo);
        Assert.False(context.EditorBox.CanRedo);
        Assert.Equal("open - Memopad", context.Window.Title);
        Assert.Equal(path, context.EditorService.Document.FilePath.Value);
    }

    [WpfFact(DisplayName = "【正常系】Insert/Delete/SelectAll:EditorBoxの選択範囲に対して操作できること")]
    public void InsertDeleteSelectAll_ShouldOperateOnSelection()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("abcdef");
        context.EditorBox.Select(2, 3);
        context.FlushDispatcher();

        context.EditorService.Insert("XY");
        context.FlushDispatcher();

        Assert.Equal("abXYf", context.EditorBox.Text);
        Assert.Equal(4, context.EditorBox.CaretIndex);
        Assert.Equal(0, context.EditorBox.SelectionLength);

        context.EditorBox.Select(0, 2);
        context.FlushDispatcher();
        context.EditorService.Delete();
        context.FlushDispatcher();
        Assert.Equal("XYf", context.EditorBox.Text);

        context.EditorService.SelectAll();
        context.FlushDispatcher();
        Assert.Equal("XYf", context.EditorBox.SelectedText);
        Assert.Equal(3, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【正常系】FindNext:前方検索・折り返し・大文字小文字の指定が反映されること")]
    public void FindNext_ShouldSearchForwardAndWrap()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("Alpha beta alpha");
        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.SetSearch("alpha", wrapAround: true);
        context.FlushDispatcher();

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(11, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        // MatchCase = true では "Alpha" のみに一致し、次は折り返して同じ位置
        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.SetSearch("Alpha", matchCase: true, wrapAround: true);
        context.FlushDispatcher();

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【正常系】FindPrev:後方検索と折り返しが反映されること")]
    public void FindPrev_ShouldSearchBackwardAndWrap()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("alpha beta alpha");
        context.SetSearch("alpha", wrapAround: true);
        context.EditorBox.CaretIndex = context.EditorBox.Text.Length;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.FindPrevCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(11, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        context.EditorBox.CaretIndex = 11;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.FindPrevCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);

        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.FindPrevCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(11, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【異常系】FindNext:未検出時に情報ダイアログが表示されること")]
    public void FindNext_NotFound_ShouldShowInformation()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("alpha");
        context.SetSearch("zzz");
        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.FindNextCommand.Execute(null);
        context.FlushDispatcher();

        context.DialogService.Received(1).ShowInformation(
            Defaults.ApplicationName,
            "\"zzz\" が見つかりません。");
        Assert.Equal(0, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【正常系/異常系】GoToLine:有効行へ移動し、範囲外では移動しないこと")]
    public void GoToLine_ShouldMoveCaretOnlyForValidLine()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("line1\r\nline2\r\nline3");
        context.EditorBox.CaretIndex = 0;
        context.FlushDispatcher();

        Assert.True(context.EditorService.GoToLine(2));
        context.FlushDispatcher();
        Assert.Equal(7, context.EditorBox.CaretIndex);
        Assert.Equal(2, context.EditorService.Document.Row.Value);

        var caretBefore = context.EditorBox.CaretIndex;
        Assert.False(context.EditorService.GoToLine(99));
        context.FlushDispatcher();
        Assert.Equal(caretBefore, context.EditorBox.CaretIndex);
    }

    [WpfFact(DisplayName = "【正常系】ReplaceNext:次の一致を置換し、末尾から折り返して置換できること")]
    public void ReplaceNext_ShouldReplaceAndWrap()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("foo bar foo");
        context.SetSearch("foo", "baz", wrapAround: true);
        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.ReplaceNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal("baz bar foo", context.EditorBox.Text);
        Assert.Equal(3, context.EditorBox.CaretIndex);

        context.EditorBox.CaretIndex = context.EditorBox.Text.Length;
        context.EditorBox.SelectionLength = 0;
        context.FlushDispatcher();

        context.ReplaceNextCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal("baz bar baz", context.EditorBox.Text);
    }

    [WpfFact(DisplayName = "【異常系】ReplaceNext:未検出時に情報ダイアログが表示されること")]
    public void ReplaceNext_NotFound_ShouldShowInformation()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("foo");
        context.SetSearch("zzz", "baz", wrapAround: true);
        context.EditorBox.CaretIndex = 0;
        context.FlushDispatcher();

        context.ReplaceNextCommand.Execute(null);
        context.FlushDispatcher();

        context.DialogService.Received(1).ShowInformation(
            Defaults.ApplicationName,
            "\"zzz\" が見つかりません。");
        Assert.Equal("foo", context.EditorBox.Text);
    }

    [WpfFact(DisplayName = "【正常系/異常系】ReplaceAll:全一致を置換し、未検出時は情報ダイアログが表示されること")]
    public void ReplaceAll_ShouldReplaceAllMatches()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("foo foo");
        context.SetSearch("foo", "bar");
        context.FlushDispatcher();

        context.ReplaceAllCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal("bar bar", context.EditorBox.Text);
        Assert.Equal(0, context.EditorBox.CaretIndex);

        // 検索語は Regex.Escape されるため、$1 は後方参照ではなくリテラルとして挿入される
        context.SetEditorText("foo");
        context.SetSearch("foo", "$1");
        context.FlushDispatcher();
        context.ReplaceAllCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal("$1", context.EditorBox.Text);

        context.SetSearch("zzz", "x");
        context.ReplaceAllCommand.Execute(null);
        context.FlushDispatcher();
        context.DialogService.Received(1).ShowInformation(
            Defaults.ApplicationName,
            "\"zzz\" が見つかりません。");
    }

    [WpfFact(DisplayName = "【正常系】TextChanged:EditorBoxのUndo/Redo状態がDocumentへ反映されること")]
    public void TextChanged_ShouldUpdateCanUndoAndCanRedo()
    {
        using var context = new MainWindowTestContext();
        context.EditorBox.Text = string.Empty;
        context.EditorBox.CaretIndex = 0;
        context.FlushDispatcher();

        context.EditorBox.AppendText("abc");
        context.FlushDispatcher();
        Assert.True(context.EditorService.Document.CanUndo.Value);
        Assert.False(context.EditorService.Document.CanRedo.Value);

        context.EditorBox.Undo();
        context.FlushDispatcher();
        Assert.False(context.EditorService.Document.CanUndo.Value);
        Assert.True(context.EditorService.Document.CanRedo.Value);
    }

    [WpfFact(DisplayName = "【正常系】SelectionChanged:行・列・キャレット・選択内容がDocumentへ反映されること")]
    public void SelectionChanged_ShouldUpdateDocumentContext()
    {
        using var context = new MainWindowTestContext();
        context.SetEditorText("line1\r\nline2");
        context.EditorBox.Select(7, 5);
        context.FlushDispatcher();

        var caretIndex = context.EditorBox.CaretIndex;

        Assert.Equal(2, context.EditorService.Document.Row.Value);
        Assert.Equal(caretIndex - 7 + 1, context.EditorService.Document.Column.Value);
        Assert.Equal(caretIndex, context.EditorService.Document.CaretIndex.Value);
        Assert.Equal("line2", context.EditorService.Document.SelectedText.Value);
        Assert.Equal(5, context.EditorService.Document.SelectionLength.Value);
    }

    [WpfFact(DisplayName = "【正常系】Title/SaveTextFileCommand:無題→未保存マーク→保存後のタイトルになること")]
    public void Title_ShouldReflectDirtyStateAndSave()
    {
        using var context = new MainWindowTestContext();
        Assert.Equal("無題 - Memopad", context.Window.Title);

        context.SetEditorText("saved content");
        context.FlushDispatcher();
        Assert.Equal("*無題 - Memopad", context.Window.Title);

        var path = Path.Combine(context.TempDirectory, "saved.txt");
        context.SetupSaveFile(path);
        context.SaveTextFileCommand.Execute(null);
        context.FlushDispatcher();

        Assert.True(File.Exists(path));
        Assert.Equal("saved content", File.ReadAllText(path));
        Assert.Equal("saved - Memopad", context.Window.Title);
        Assert.False(context.EditorService.Document.IsDirty.CurrentValue);
    }

    [WpfFact(DisplayName = "【正常系】Settings:ズーム・折り返し設定がEditorBoxへ反映されること")]
    public void Settings_ShouldUpdateFontSizeAndTextWrapping()
    {
        using var context = new MainWindowTestContext();
        Assert.Equal(Defaults.FontSize, context.EditorBox.FontSize);
        Assert.Equal(TextWrapping.NoWrap, context.EditorBox.TextWrapping);

        context.SettingsService.Settings.ZoomLevel.Value = 200;
        context.FlushDispatcher();
        Assert.Equal(Defaults.FontSize * 2.0, context.EditorBox.FontSize, 3);

        context.ToggleWordWrapCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(TextWrapping.Wrap, context.EditorBox.TextWrapping);

        context.ToggleWordWrapCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal(TextWrapping.NoWrap, context.EditorBox.TextWrapping);

        context.ZoomCommand.Execute(ZoomOperation.In);
        context.FlushDispatcher();
        Assert.Equal(210, context.SettingsService.Settings.ZoomLevel.Value);
        Assert.Equal(Defaults.FontSize * 2.1, context.EditorBox.FontSize, 3);
    }

    [WpfFact(DisplayName = "【正常系】Closing:ウィンドウを閉じるとExitCommandへ委譲されること")]
    public void Closing_ShouldExecuteExitCommand()
    {
        using var context = new MainWindowTestContext();

        context.Window.Close();

        context.ExitCommand.Received(1).Execute(null);
        Assert.True(context.Window.IsVisible);
    }

    [WpfFact(DisplayName = "【正常系】TextChanged:入力が即時にDocument.Textと未保存状態へ反映されること")]
    public void Typing_ShouldUpdateDocumentTextImmediately()
    {
        using var context = new MainWindowTestContext();
        context.EditorBox.Text = string.Empty;
        context.EditorBox.CaretIndex = 0;
        context.FlushDispatcher();

        context.EditorBox.AppendText("typed");
        context.FlushDispatcher();

        Assert.Equal("typed", context.EditorService.Document.Text.Value);
        Assert.True(context.EditorService.Document.IsDirty.CurrentValue);
        Assert.Equal("*無題 - Memopad", context.Window.Title);
    }

    [WpfFact(DisplayName = "【正常系】SaveTextFileCommand:入力直後に保存しても最新の入力内容が保存されること")]
    public void SaveImmediatelyAfterTyping_ShouldSaveLatestText()
    {
        using var context = new MainWindowTestContext();
        var path = Path.Combine(context.TempDirectory, "immediate-save.txt");

        context.SetEditorText("base");
        context.SetupSaveFile(path);
        context.SaveTextFileCommand.Execute(null);
        context.FlushDispatcher();
        Assert.Equal("base", File.ReadAllText(path));

        // 入力直後（従来のデバウンス期間内）に保存しても最新内容が書き出されること
        context.EditorBox.CaretIndex = context.EditorBox.Text.Length;
        context.EditorBox.AppendText("X");
        context.FlushDispatcher();

        context.SaveTextFileCommand.Execute(null);
        context.FlushDispatcher();

        Assert.Equal("baseX", File.ReadAllText(path));
        Assert.False(context.EditorService.Document.IsDirty.CurrentValue);
    }
}
