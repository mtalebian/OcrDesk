using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Navigation;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace OcrDesk;

public partial class MainWindow : Window
{
    private byte[]? _imageBytes;
    private string? _imageName;

    public MainWindow()
    {
        InitializeComponent();
        UpdateEngineSetupLink();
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
                if (image is null) { StatusText.Text = "Clipboard does not contain a readable image."; return; }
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
            else StatusText.Text = "No image found in the clipboard.";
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
        _imageName = name;
        PreviewImage.Source = bitmap;
        PreviewImage.Visibility = Visibility.Visible;
        EmptyImageState.Visibility = Visibility.Collapsed;
        ImageNameText.Text = name;
        ImageNameText.ToolTip = name;
        ImageSizeText.Text = $"{bitmap.PixelWidth} × {bitmap.PixelHeight}";
        SetOcrBusy(false);
        StatusText.Text = "Image ready. Select Extract text to run OCR.";
        await Task.CompletedTask;
    }

    private async void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        if (_imageBytes is null) return;
        SetOcrBusy(true);
        var selectedEngine = (OcrEngineSelector.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Windows";
        var engineName = (OcrEngineSelector.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Windows OCR";
        StatusText.Text = $"Recognizing with {engineName}…";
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

            ExtractedTextBox.Text = recognizedText;
            StatusText.Text = string.IsNullOrWhiteSpace(recognizedText) ? $"{engineName} found no text." : $"Text extracted from {_imageName} with {engineName}.";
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

    private async void CompareEngines_Click(object sender, RoutedEventArgs e)
    {
        if (_imageBytes is null || PreviewImage.Source is not BitmapSource bitmap) return;
        var imageBytes = _imageBytes;
        SetOcrBusy(true);
        var imagePath = Path.Combine(Path.GetTempPath(), $"OcrDesk-Compare-{Guid.NewGuid():N}.png");
        try
        {
            await File.WriteAllBytesAsync(imagePath, CreatePngBytes(bitmap));
            var results = await RunAllEnginesAsync(imageBytes, imagePath);
            var comparisonWindow = new ComparisonWindow(results) { Owner = this };
            comparisonWindow.ShowDialog();
            StatusText.Text = "Engine comparison complete.";
        }
        catch (Exception ex) { ShowError("Could not compare OCR engines", ex); }
        finally
        {
            try { File.Delete(imagePath); } catch (IOException) { }
            SetOcrBusy(false);
        }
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
            var results = await RunAllEnginesAsync(imageBytes, imagePath);
            var newline = Environment.NewLine;
            ExtractedTextBox.Text = string.Join(newline + newline + newline + newline, results.Select(result =>
            {
                var text = result.Error is not null
                    ? $"[Unavailable] {result.Error}"
                    : string.IsNullOrWhiteSpace(result.Text) ? "No text recognized." : result.Text;
                return $"{result.Engine}{newline}{text}";
            }));
            StatusText.Text = "All OCR engine results are in Extracted Text.";
        }
        catch (Exception ex) { ShowError("Could not extract with all engines", ex); }
        finally
        {
            try { File.Delete(imagePath); } catch (IOException) { }
            SetOcrBusy(false);
        }
    }

    private async Task<List<OcrComparisonResult>> RunAllEnginesAsync(byte[] imageBytes, string imagePath)
    {
        var results = new List<OcrComparisonResult>();
        var engines = new[] { "Windows OCR", "Tesseract 5", "RapidOCR", "PaddleOCR" };
        foreach (var engine in engines)
        {
            StatusText.Text = $"Running {engine}…";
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
                results.Add(new OcrComparisonResult(engine, text, null));
            }
            catch (Exception ex) { results.Add(new OcrComparisonResult(engine, null, ex.Message)); }
        }
        return results;
    }

    private void SetOcrBusy(bool isBusy)
    {
        OpenButton.IsEnabled = !isBusy;
        PasteButton.IsEnabled = !isBusy;
        OcrEngineSelector.IsEnabled = !isBusy;
        ExtractButton.IsEnabled = !isBusy && _imageBytes is not null;
        ExtractAllButton.IsEnabled = !isBusy && _imageBytes is not null;
        CompareButton.IsEnabled = !isBusy && _imageBytes is not null;
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ExtractedTextBox.Text)) { StatusText.Text = "There is no extracted text to copy."; return; }
        Clipboard.SetText(ExtractedTextBox.Text);
        StatusText.Text = "Extracted text copied to clipboard.";
    }

    private void ClearNotes_Click(object sender, RoutedEventArgs e) => NotesTextBox.Clear();

    private void ShowError(string title, Exception ex)
    {
        StatusText.Text = title + ".";
        MessageBox.Show(this, $"{title}.\n\n{ex.Message}", "OcrDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
