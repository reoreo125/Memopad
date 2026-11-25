using System.Text;
using NSubstitute;
using R3;
using Reoreo125.Memopad.Models;
using Reoreo125.Memopad.Models.TextProcessing;
using IDialogService = Reoreo125.Memopad.Models.IDialogService;

namespace Reoreo125.Memopad.Tests.Integration.Services;

/// <summary>
/// Phase 1: 実 EditorService + 実 TextFileService + 実 SettingsService を
/// 実ファイルに対して組み合わせ、サービス間のつなぎ目を検証する。
/// </summary>
[Trait("Category", "Integration")]
public sealed class EditorServiceIntegrationTests : IDisposable
{
    private static readonly string SettingsFilePath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory,
        $"{typeof(SettingsService).Assembly.GetName().Name}.settings");

    private readonly string _tempDirectory;
    private readonly IDialogService _dialogService;
    private readonly SettingsService _settingsService;
    private readonly TextFileService _textFileService;
    private readonly EditorService _editorService;

    public EditorServiceIntegrationTests()
    {
        // テスト出力先に残った設定ファイルの影響を排除する
        DeleteSettingsFile();

        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "MemopadIntegrationTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        _dialogService = Substitute.For<IDialogService>();
        _settingsService = new SettingsService();
        _textFileService = new TextFileService();
        _editorService = new EditorService(_textFileService, _settingsService, _dialogService);
    }

    public void Dispose()
    {
        _editorService.Dispose();
        _settingsService.Dispose();
        DeleteSettingsFile();

        try
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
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

    #region LoadText

    [Fact(DisplayName = "【正常系】LoadText:UTF-8(LF)を読み込むと本文・エンコーディング・改行・パスがDocumentに反映されること")]
    public void LoadText_Utf8Lf_ShouldPopulateDocument()
    {
        var path = CreateFile(
            "utf8-lf.txt",
            "alpha\nbeta",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            hasBom: false,
            LineEnding.LF);

        string? notifiedContent = null;
        using var subscription = _editorService.RequestLoadText.Subscribe(
            content => notifiedContent = content);

        _editorService.LoadText(path);

        Assert.Equal("alpha\r\nbeta", _editorService.Document.Text.Value);
        Assert.Equal("alpha\r\nbeta", _editorService.Document.BaseText.Value);
        Assert.Equal(path, _editorService.Document.FilePath.Value);
        Assert.Equal(Encoding.UTF8.CodePage, _editorService.Document.Encoding.Value.CodePage);
        Assert.False(_editorService.Document.HasBom.Value);
        Assert.Equal(LineEnding.LF, _editorService.Document.LineEnding.Value);
        Assert.False(_editorService.Document.IsDirty.CurrentValue);
        Assert.Equal("alpha\r\nbeta", notifiedContent);
        Assert.Equal(_tempDirectory, _settingsService.Settings.LastOpenedFolderPath.Value);
        Assert.Equal("utf8-lf - Memopad", _editorService.Document.Title.CurrentValue);
    }

    [Fact(DisplayName = "【正常系】LoadText:空ファイルを読み込むと既定の状態になること")]
    public void LoadText_EmptyFile_ShouldUseDefaults()
    {
        var path = Path.Combine(_tempDirectory, "empty.txt");
        File.WriteAllBytes(path, Array.Empty<byte>());

        _editorService.LoadText(path);

        Assert.Equal(string.Empty, _editorService.Document.Text.Value);
        Assert.Equal(string.Empty, _editorService.Document.BaseText.Value);
        Assert.Equal(path, _editorService.Document.FilePath.Value);
        Assert.Equal(Defaults.Encoding.CodePage, _editorService.Document.Encoding.Value.CodePage);
        Assert.Equal(Defaults.HasBOM, _editorService.Document.HasBom.Value);
        Assert.Equal(Defaults.LineEnding, _editorService.Document.LineEnding.Value);
        Assert.False(_editorService.Document.IsDirty.CurrentValue);
    }

    [Fact(DisplayName = "【異常系】LoadText:存在しないファイルを読み込むと状態を保持したままエラーが通知されること")]
    public void LoadText_MissingFile_ShouldKeepStateAndShowError()
    {
        var existingPath = Path.Combine(_tempDirectory, "keep.txt");
        _editorService.Document.Text.Value = "keep";
        _editorService.Document.BaseText.Value = "keep";
        _editorService.Document.FilePath.Value = existingPath;
        _editorService.Document.Encoding.Value = Encoding.Unicode;
        _editorService.Document.HasBom.Value = true;
        _editorService.Document.LineEnding.Value = LineEnding.CR;

        var notified = false;
        using var subscription = _editorService.RequestLoadText.Subscribe(_ => notified = true);

        _editorService.LoadText(Path.Combine(_tempDirectory, "missing.txt"));

        Assert.False(notified);
        Assert.Equal("keep", _editorService.Document.Text.Value);
        Assert.Equal("keep", _editorService.Document.BaseText.Value);
        Assert.Equal(existingPath, _editorService.Document.FilePath.Value);
        Assert.Equal(Encoding.Unicode.CodePage, _editorService.Document.Encoding.Value.CodePage);
        Assert.True(_editorService.Document.HasBom.Value);
        Assert.Equal(LineEnding.CR, _editorService.Document.LineEnding.Value);
        _dialogService.Received(1).ShowError(
            Defaults.ApplicationName,
            "ファイルの読み込みに失敗しました。");
    }

    #endregion

    #region SaveText

    [Theory(DisplayName = "【正常系】Save/Load:エンコーディング・BOM・改行コードを保持して保存・再読み込みできること")]
    [InlineData("utf-8", false, LineEnding.CRLF)]
    [InlineData("utf-8", true, LineEnding.LF)]
    [InlineData("shift_jis", false, LineEnding.CR)]
    public void SaveAndReload_ShouldPreserveEncodingBomAndLineEnding(
        string encodingName,
        bool hasBom,
        LineEnding lineEnding)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var encoding = encodingName switch
        {
            "utf-8" => new UTF8Encoding(hasBom),
            "shift_jis" => Encoding.GetEncoding("Shift_JIS"),
            _ => throw new ArgumentOutOfRangeException(nameof(encodingName)),
        };
        var content = encodingName == "shift_jis" ? "テスト\r\nコンテンツ" : "alpha\r\nbeta";
        var path = Path.Combine(
            _tempDirectory,
            $"roundtrip-{encodingName}-{hasBom}-{lineEnding}.txt");

        var saveResult = _textFileService.Save(path, content, encoding, hasBom, lineEnding);
        Assert.True(saveResult.IsSuccess);

        var rawBytes = File.ReadAllBytes(path);
        var preamble = hasBom ? encoding.GetPreamble() : Array.Empty<byte>();
        Assert.True(preamble.AsSpan().SequenceEqual(rawBytes.AsSpan(0, preamble.Length)));

        var rawText = encoding.GetString(
            rawBytes,
            preamble.Length,
            rawBytes.Length - preamble.Length);
        var expectedLineEnding = TextFileService.GetStringFromLineEnding(lineEnding);
        Assert.Equal(content.Replace("\r\n", expectedLineEnding), rawText);

        _editorService.LoadText(path);

        Assert.Equal(content, _editorService.Document.Text.Value);
        Assert.Equal(encoding.CodePage, _editorService.Document.Encoding.Value.CodePage);
        Assert.Equal(hasBom, _editorService.Document.HasBom.Value);
        Assert.Equal(lineEnding, _editorService.Document.LineEnding.Value);
        Assert.False(_editorService.Document.IsDirty.CurrentValue);
    }

    [Fact(DisplayName = "【正常系】SaveText:編集内容を保存し、再読み込みしても内容が一致すること")]
    public void SaveText_EditThenSaveAndReload_ShouldRoundTrip()
    {
        var path = Path.Combine(_tempDirectory, "roundtrip.txt");
        _editorService.Document.Text.Value = "line1\r\nline2";
        _editorService.Document.Encoding.Value = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        _editorService.Document.HasBom.Value = true;
        _editorService.Document.LineEnding.Value = LineEnding.LF;
        Assert.True(_editorService.Document.IsDirty.CurrentValue);

        Assert.True(_editorService.SaveText(path));
        Assert.True(File.Exists(path));
        Assert.Equal("line1\r\nline2", _editorService.Document.BaseText.Value);
        Assert.False(_editorService.Document.IsDirty.CurrentValue);
        Assert.Equal(path, _editorService.Document.FilePath.Value);
        Assert.Equal(_tempDirectory, _settingsService.Settings.LastOpenedFolderPath.Value);

        var rawBytes = File.ReadAllBytes(path);
        var preamble = Encoding.UTF8.GetPreamble();
        Assert.True(preamble.AsSpan().SequenceEqual(rawBytes.AsSpan(0, preamble.Length)));
        var rawText = Encoding.UTF8.GetString(
            rawBytes,
            preamble.Length,
            rawBytes.Length - preamble.Length);
        Assert.Equal("line1\nline2", rawText);

        _editorService.Reset();
        _editorService.LoadText(path);

        Assert.Equal("line1\r\nline2", _editorService.Document.Text.Value);
        Assert.Equal(Encoding.UTF8.CodePage, _editorService.Document.Encoding.Value.CodePage);
        Assert.True(_editorService.Document.HasBom.Value);
        Assert.Equal(LineEnding.LF, _editorService.Document.LineEnding.Value);
    }

    [Fact(DisplayName = "【異常系】SaveText:保存に失敗するとBaseText・IsDirty・最終フォルダが更新されないこと")]
    public void SaveText_InvalidPath_ShouldKeepStateAndShowError()
    {
        var existingPath = Path.Combine(_tempDirectory, "existing.txt");
        _editorService.Document.Text.Value = "dirty text";
        _editorService.Document.BaseText.Value = "saved text";
        _editorService.Document.FilePath.Value = existingPath;
        _settingsService.Settings.LastOpenedFolderPath.Value = _tempDirectory;

        var invalidPath = Path.Combine(_tempDirectory, "missing-directory", "file.txt");

        var result = _editorService.SaveText(invalidPath);

        Assert.False(result);
        Assert.Equal("saved text", _editorService.Document.BaseText.Value);
        Assert.True(_editorService.Document.IsDirty.CurrentValue);
        Assert.Equal(existingPath, _editorService.Document.FilePath.Value);
        Assert.Equal(_tempDirectory, _settingsService.Settings.LastOpenedFolderPath.Value);
        _dialogService.Received(1).ShowError(
            Defaults.ApplicationName,
            "ファイルの書き込みに失敗しました。");
    }

    #endregion

    #region IsDirty / Settings

    [Fact(DisplayName = "【正常系】IsDirty:読み込み後false、編集後true、保存後falseになること")]
    public void IsDirty_ShouldTrackLoadEditAndSave()
    {
        var path = CreateFile(
            "dirty.txt",
            "initial",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            hasBom: false,
            LineEnding.CRLF);

        _editorService.LoadText(path);
        Assert.False(_editorService.Document.IsDirty.CurrentValue);

        _editorService.Document.Text.Value = "changed";
        Assert.True(_editorService.Document.IsDirty.CurrentValue);

        Assert.True(_editorService.SaveText());
        Assert.False(_editorService.Document.IsDirty.CurrentValue);
        Assert.Equal("changed", File.ReadAllText(path));
    }

    [Fact(DisplayName = "【正常系】SettingsService:保存成功で記録した最終フォルダが再生成後も復元されること")]
    public void SaveText_ShouldPersistLastOpenedFolder()
    {
        var path = Path.Combine(_tempDirectory, "settings.txt");
        _editorService.Document.Text.Value = "content";

        Assert.True(_editorService.SaveText(path));
        Assert.Equal(_tempDirectory, _settingsService.Settings.LastOpenedFolderPath.Value);

        // Debounce を待たずに、破棄時保存と同じ経路で確実に書き出す
        _settingsService.Save();

        using var reloaded = new SettingsService();
        Assert.Equal(_tempDirectory, reloaded.Settings.LastOpenedFolderPath.Value);
    }

    #endregion

    private string CreateFile(
        string fileName,
        string content,
        Encoding encoding,
        bool hasBom,
        LineEnding lineEnding)
    {
        var path = Path.Combine(_tempDirectory, fileName);
        var result = _textFileService.Save(path, content, encoding, hasBom, lineEnding);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"テスト用ファイルを作成できませんでした: {path}");
        }

        return path;
    }

    private static void DeleteSettingsFile()
    {
        if (File.Exists(SettingsFilePath))
        {
            File.Delete(SettingsFilePath);
        }
    }
}
