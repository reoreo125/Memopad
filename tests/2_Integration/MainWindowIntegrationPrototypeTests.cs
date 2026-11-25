using Reoreo125.Memopad.Tests.TestHelpers.Integration;
using Reoreo125.Memopad.ViewModels.Windows;

namespace Reoreo125.Memopad.Tests.Integration;

/// <summary>
/// Phase 0: MainWindow 結合テストの実現性を確認するための試作テスト。
/// 実サービス・実 MainWindow・実 TextBox を WPF スレッド上で組み合わせる。
/// </summary>
[Trait("Category", "Integration")]
public class MainWindowIntegrationPrototypeTests
{
    [WpfFact(DisplayName = "【正常系】MainWindow:実サービスで生成でき、DataContextとEditorBoxが接続されること")]
    public void CreateWindow_WithRealServices_ShouldWireDataContextAndEditorBox()
    {
        using var context = new MainWindowTestContext();
        context.FlushDispatcher();

        Assert.IsType<MainWindowViewModel>(context.Window.DataContext);
        Assert.Same(context.ViewModel, context.Window.DataContext);
        Assert.NotNull(context.EditorBox);
        Assert.Equal("無題 - Memopad", context.Window.Title);
    }

    [WpfFact(DisplayName = "【正常系】Insert:EditorBoxへ挿入され、キャレットが挿入末尾に移動すること")]
    public void Insert_ShouldUpdateEditorBoxAndCaret()
    {
        using var context = new MainWindowTestContext();
        context.EditorBox.Text = "abc";
        context.EditorBox.CaretIndex = 1;
        context.EditorBox.SelectionLength = 0;

        context.EditorService.Insert("XYZ");
        context.FlushDispatcher();

        Assert.Equal("aXYZbc", context.EditorBox.Text);
        Assert.Equal(4, context.EditorBox.CaretIndex);
        Assert.Equal(0, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【正常系】FindNext:一致箇所が選択され、成功が返ること")]
    public void FindNext_ShouldSelectMatchAndReturnSuccess()
    {
        using var context = new MainWindowTestContext();
        context.EditorBox.Text = "alpha beta alpha";
        context.EditorBox.CaretIndex = 0;
        context.EditorBox.SelectionLength = 0;
        context.EditorService.Document.SearchText.Value = "alpha";

        var first = context.EditorService.FindNext();

        Assert.True(first);
        Assert.Equal(0, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);
        Assert.Equal("alpha", context.EditorBox.SelectedText);

        var second = context.EditorService.FindNext();

        Assert.True(second);
        Assert.Equal(11, context.EditorBox.SelectionStart);
        Assert.Equal(5, context.EditorBox.SelectionLength);
    }

    [WpfFact(DisplayName = "【正常系】GoToLine:指定行へキャレットが移動し、行番号が更新されること")]
    public void GoToLine_ShouldMoveCaretAndUpdateRow()
    {
        using var context = new MainWindowTestContext();
        context.EditorBox.Text = "line1\r\nline2\r\nline3";
        context.EditorBox.CaretIndex = 0;
        context.FlushDispatcher();

        var result = context.EditorService.GoToLine(2);
        context.FlushDispatcher();

        Assert.True(result);
        Assert.Equal(2, context.EditorService.Document.Row.Value);
        Assert.Equal("line1\r\n".Length, context.EditorBox.CaretIndex);
    }
}
