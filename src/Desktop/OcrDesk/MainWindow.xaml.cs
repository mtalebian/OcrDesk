using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Navigation;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace OcrDesk;

public partial class MainWindow : Window
{
    private byte[]? _imageBytes;
    private bool _isUpdatingExtractedText;
    private bool _isApplyingSearchHighlights;
    private int _currentSearchMatchIndex = -1;
    private readonly List<TextRange> _searchMatches = [];
    private readonly DispatcherTimer _notesSaveTimer;
    private readonly SemaphoreSlim _notesSaveSemaphore = new(1, 1);
    private bool _isLoadingNotes;
    private bool _isClosingSaveInProgress;
    private bool _allowWindowClose;

    public MainWindow()
    {
        InitializeComponent();
        _notesSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _notesSaveTimer.Tick += async (_, _) =>
        {
            _notesSaveTimer.Stop();
            try { await SaveNotesAsync(); }
            catch (Exception) { }
        };
        UpdateEngineSetupLink();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _isLoadingNotes = true;
        try
        {
            var notesPath = GetNotesPath();
            if (File.Exists(notesPath))
                NotesTextBox.Text = await File.ReadAllTextAsync(notesPath);
        }
        catch (Exception) { }
        finally { _isLoadingNotes = false; }
    }

    private void NotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoadingNotes) return;
        _notesSaveTimer.Stop();
        _notesSaveTimer.Start();
    }

    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowWindowClose) return;
        e.Cancel = true;
        if (_isClosingSaveInProgress) return;
        _isClosingSaveInProgress = true;
        _notesSaveTimer.Stop();
        try { await SaveNotesAsync(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save your notes before closing.\n\n{ex.Message}", "OcrDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _allowWindowClose = true;
        e.Cancel = false;
    }

    private static string GetNotesPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OcrDesk", "notes.txt");

    private async Task SaveNotesAsync()
    {
        await _notesSaveSemaphore.WaitAsync();
        try
        {
            var notesPath = GetNotesPath();
            Directory.CreateDirectory(Path.GetDirectoryName(notesPath)!);
            await File.WriteAllTextAsync(notesPath, NotesTextBox.Text);
        }
        finally { _notesSaveSemaphore.Release(); }
    }

    private void OcrEngineSelector_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateEngineSetupLink();

    private void UpdateEngineSetupLink()
    {
        if (EngineSetupLink is null || OcrEngineSelector.SelectedItem is not ComboBoxItem item) return;
        var link = item.Tag?.ToString() switch
        {
            "Tesseract" => ("Get Tesseract", "https://github.com/UB-Mannheim/tesseract/wiki"),
            "RapidOCR" => ("RapidOCR install", "https://github.com/RapidAI/RapidOCRDocs/blob/main/docs/install_usage/rapidocr/install.en.md"),
            "PaddleOCR" => ("PaddleOCR install", "https://www.paddleocr.ai/main/en/version3.x/installation.html"),
            _ => ((string Label, string Url)?)null
        };

        if (link is null)
        {
            EngineSetupLinkContainer.Visibility = Visibility.Collapsed;
            EngineSetupLink.NavigateUri = null;
            EngineSetupLink.Inlines.Clear();
            return;
        }

        EngineSetupLink.Inlines.Clear();
        EngineSetupLink.Inlines.Add(new Run(link.Value.Label));
        EngineSetupLink.NavigateUri = new Uri(link.Value.Url);
        EngineSetupLinkContainer.Visibility = Visibility.Visible;
    }

    private void EngineSetupLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { ShowError("The setup page could not be opened", ex); }
        e.Handled = true;
    }

    private async void OpenImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an image",
            Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            await LoadImageAsync(await File.ReadAllBytesAsync(dialog.FileName), Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex) { ShowError("The image could not be opened", ex); }
    }

    private async void PasteImage_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image is null) return;
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                await LoadImageAsync(stream.ToArray(), "Clipboard image");
            }
            else if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Count > 0)
            {
                var path = Clipboard.GetFileDropList()[0];
                if (!string.IsNullOrWhiteSpace(path))
                    await LoadImageAsync(await File.ReadAllBytesAsync(path), Path.GetFileName(path));
            }
            else return;
        }
        catch (Exception ex) { ShowError("The clipboard image could not be read", ex); }
    }

    private async Task LoadImageAsync(byte[] bytes, string name)
    {
        using var check = new MemoryStream(bytes, writable: false);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = check;
        bitmap.EndInit();
        bitmap.Freeze();
        if (bitmap.PixelWidth == 0 || bitmap.PixelHeight == 0) throw new InvalidDataException("The selected file is not a supported image.");

        _imageBytes = bytes;
        PreviewImage.Source = bitmap;
        PreviewImage.Visibility = Visibility.Visible;
        EmptyImageState.Visibility = Visibility.Collapsed;
        ImageNameText.Text = name;
        ImageNameText.Visibility = Visibility.Visible;
        ImageNameText.ToolTip = name;
        ImageSizeText.Text = $"{bitmap.PixelWidth} × {bitmap.PixelHeight}";
        SetOcrBusy(false);
        await Task.CompletedTask;
    }

    private async void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        if (_imageBytes is null) return;
        SetOcrBusy(true);
        var selectedEngine = (OcrEngineSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Windows";
        try
        {
            string recognizedText;
            if (selectedEngine == "Windows")
            {
                recognizedText = await RecognizeWithWindowsAsync(_imageBytes);
            }
            else
            {
                var pngBytes = CreatePngBytes(PreviewImage.Source as BitmapSource
                    ?? throw new InvalidOperationException("The image preview is unavailable."));
                var tempPath = Path.Combine(Path.GetTempPath(), $"OcrDesk-{Guid.NewGuid():N}.png");
                try
                {
                    await File.WriteAllBytesAsync(tempPath, pngBytes);
                    recognizedText = selectedEngine switch
                    {
                        "Tesseract" => await ExternalOcrEngines.RunTesseractAsync(tempPath),
                        "RapidOCR" => await ExternalOcrEngines.RunRapidOcrAsync(tempPath),
                        "PaddleOCR" => await ExternalOcrEngines.RunPaddleOcrAsync(tempPath),
                        _ => throw new InvalidOperationException("Choose a supported OCR engine.")
                    };
                }
                finally
                {
                    try { File.Delete(tempPath); } catch (IOException) { }
                }
            }

            SetExtractedText(recognizedText);
        }
        catch (Exception ex) { ShowError("Text extraction failed", ex); }
        finally { SetOcrBusy(false); }
    }

    private static async Task<string> RecognizeWithWindowsAsync(byte[] imageBytes)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null)
            throw new InvalidOperationException("Windows OCR language is unavailable. Add an OCR language in Windows Settings.");

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(imageBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(softwareBitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text));
    }

    private static byte[] CreatePngBytes(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private void PreviewImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (PreviewImage.Source is not BitmapSource bitmap) return;
        e.Handled = true;
        new ImageViewerWindow(bitmap) { Owner = this }.ShowDialog();
    }

    private async void ExtractAll_Click(object sender, RoutedEventArgs e)
    {
        if (_imageBytes is null || PreviewImage.Source is not BitmapSource bitmap) return;
        var imageBytes = _imageBytes;
        SetOcrBusy(true);
        var imagePath = Path.Combine(Path.GetTempPath(), $"OcrDesk-ExtractAll-{Guid.NewGuid():N}.png");
        try
        {
            await File.WriteAllBytesAsync(imagePath, CreatePngBytes(bitmap));
            var newline = Environment.NewLine;
            var sections = new List<string>();
            var engines = new[] { "Windows OCR", "Tesseract 5", "RapidOCR", "PaddleOCR" };
            foreach (var engine in engines)
            {
                await Task.Yield();
                try
                {
                    var text = engine switch
                    {
                        "Windows OCR" => await RecognizeWithWindowsAsync(imageBytes),
                        "Tesseract 5" => await ExternalOcrEngines.RunTesseractAsync(imagePath),
                        "RapidOCR" => await ExternalOcrEngines.RunRapidOcrAsync(imagePath),
                        "PaddleOCR" => await ExternalOcrEngines.RunPaddleOcrAsync(imagePath),
                        _ => string.Empty
                    };
                    sections.Add($"{engine}{newline}{(string.IsNullOrWhiteSpace(text) ? "No text recognized." : text)}");
                }
                catch (Exception ex) { sections.Add($"{engine}{newline}[Unavailable] {ex.Message}"); }
            }
            SetExtractedText(string.Join(newline + newline + newline + newline, sections));
        }
        catch (Exception ex) { ShowError("Could not extract with all engines", ex); }
        finally
        {
            try { File.Delete(imagePath); } catch (IOException) { }
            SetOcrBusy(false);
        }
    }

    private void SetOcrBusy(bool isBusy)
    {
        OpenButton.IsEnabled = !isBusy;
        PasteButton.IsEnabled = !isBusy;
        OcrEngineSelector.IsEnabled = !isBusy;
        ExtractButton.IsEnabled = !isBusy && _imageBytes is not null;
        ExtractAllButton.IsEnabled = !isBusy && _imageBytes is not null;
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        var text = GetExtractedText();
        if (string.IsNullOrEmpty(text)) return;
        Clipboard.SetText(text);
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => SelectSearchMatch(forward: true, fromBeginning: true);

    private void ExtractedTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingExtractedText || _isApplyingSearchHighlights) return;
        if (!string.IsNullOrWhiteSpace(SearchTextBox.Text))
            SelectSearchMatch(forward: true, fromBeginning: true);
        else
            ClearSearchHighlights();
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => SelectSearchMatch(forward: true);

    private void FindPrevious_Click(object sender, RoutedEventArgs e) => SelectSearchMatch(forward: false);

    private void SearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        SelectSearchMatch(forward: Keyboard.Modifiers != ModifierKeys.Shift);
        e.Handled = true;
    }

    private void SelectSearchMatch(bool forward, bool fromBeginning = false)
    {
        if (_isApplyingSearchHighlights) return;
        _isApplyingSearchHighlights = true;
        try { SelectSearchMatchCore(forward, fromBeginning); }
        finally { _isApplyingSearchHighlights = false; }
    }

    private void SelectSearchMatchCore(bool forward, bool fromBeginning)
    {
        var query = SearchTextBox.Text;
        var text = GetExtractedText();
        if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(text))
        {
            SearchMatchStatus.Text = string.Empty;
            _searchMatches.Clear();
            _currentSearchMatchIndex = -1;
            ClearSearchHighlights();
            return;
        }

        ClearSearchHighlights();
        _searchMatches.Clear();
        foreach (var paragraph in ExtractedTextBox.Document.Blocks.OfType<Paragraph>())
        {
            var runs = paragraph.Inlines.OfType<Run>().ToList();
            var paragraphText = string.Concat(runs.Select(run => run.Text));
            var searchFrom = 0;
            while (searchFrom <= paragraphText.Length - query.Length)
            {
                var found = paragraphText.IndexOf(query, searchFrom, StringComparison.CurrentCultureIgnoreCase);
                if (found < 0) break;
                var start = GetParagraphTextPosition(runs, found, LogicalDirection.Forward);
                var end = GetParagraphTextPosition(runs, found + query.Length, LogicalDirection.Backward);
                _searchMatches.Add(new TextRange(start, end));
                searchFrom = found + query.Length;
            }
        }

        if (_searchMatches.Count == 0)
        {
            SearchMatchStatus.Text = "0 matches";
            _currentSearchMatchIndex = -1;
            return;
        }

        if (fromBeginning)
            _currentSearchMatchIndex = 0;
        else if (forward)
            _currentSearchMatchIndex = (_currentSearchMatchIndex + 1) % _searchMatches.Count;
        else
            _currentSearchMatchIndex = (_currentSearchMatchIndex - 1 + _searchMatches.Count) % _searchMatches.Count;

        for (var index = 0; index < _searchMatches.Count; index++)
        {
            var brush = index == _currentSearchMatchIndex
                ? new SolidColorBrush(Color.FromRgb(255, 190, 75))
                : new SolidColorBrush(Color.FromRgb(255, 236, 170));
            _searchMatches[index].ApplyPropertyValue(TextElement.BackgroundProperty, brush);
        }
        var selectedMatch = _searchMatches[_currentSearchMatchIndex];
        ExtractedTextBox.Selection.Select(selectedMatch.Start, selectedMatch.End);
        if (selectedMatch.Start.Parent is FrameworkContentElement contentElement)
            contentElement.BringIntoView();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            var characterRect = selectedMatch.Start.GetCharacterRect(LogicalDirection.Forward);
            if (characterRect.IsEmpty) return;
            var targetOffset = Math.Max(0, ExtractedTextBox.VerticalOffset + characterRect.Top - 24);
            ExtractedTextBox.ScrollToVerticalOffset(targetOffset);
        }));
        SearchMatchStatus.Text = $"{_currentSearchMatchIndex + 1} of {_searchMatches.Count}";
    }

    private static TextPointer GetParagraphTextPosition(IReadOnlyList<Run> runs, int offset, LogicalDirection direction)
    {
        var consumed = 0;
        for (var index = 0; index < runs.Count; index++)
        {
            var run = runs[index];
            var runEnd = consumed + run.Text.Length;
            var belongsToThisRun = offset < runEnd
                || offset == runEnd && (direction == LogicalDirection.Backward || index == runs.Count - 1);
            if (belongsToThisRun)
                return run.ContentStart.GetPositionAtOffset(offset - consumed, direction);
            consumed = runEnd;
        }

        if (runs.Count > 0 && offset == consumed)
            return runs[^1].ContentEnd;
        throw new ArgumentOutOfRangeException(nameof(offset));
    }

    private void ClearSearchHighlights()
    {
        var wasApplying = _isApplyingSearchHighlights;
        _isApplyingSearchHighlights = true;
        try
        {
            foreach (var paragraph in ExtractedTextBox.Document.Blocks.OfType<Paragraph>())
                foreach (var run in paragraph.Inlines.OfType<Run>())
                    run.Background = Brushes.Transparent;
        }
        finally { _isApplyingSearchHighlights = wasApplying; }
    }

    private void SetExtractedText(string text)
    {
        _isUpdatingExtractedText = true;
        try
        {
            var document = ExtractedTextBox.Document;
            document.Blocks.Clear();
            var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            foreach (var line in normalized.Split('\n'))
            {
                var paragraph = new Paragraph { Margin = new Thickness(0) };
                if (line.Length > 0) paragraph.Inlines.Add(new Run(line));
                document.Blocks.Add(paragraph);
            }
        }
        finally { _isUpdatingExtractedText = false; }

        if (!string.IsNullOrWhiteSpace(SearchTextBox.Text)) SelectSearchMatch(forward: true, fromBeginning: true);
        else ClearSearchHighlights();
    }

    private string GetExtractedText()
    {
        var text = new TextRange(ExtractedTextBox.Document.ContentStart, ExtractedTextBox.Document.ContentEnd).Text;
        return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2]
            : text.EndsWith('\n') ? text[..^1]
            : text;
    }

    private void ClearNotes_Click(object sender, RoutedEventArgs e) => NotesTextBox.Clear();

    private void ShowError(string title, Exception ex)
    {
        MessageBox.Show(this, $"{title}.\n\n{ex.Message}", "OcrDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
