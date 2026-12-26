using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace OcrDesk;

public partial class MainWindow : Window
{
    private byte[]? _imageBytes;
    private string? _imageName;

    public MainWindow() => InitializeComponent();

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
        ExtractButton.IsEnabled = true;
        StatusText.Text = "Image ready. Select Extract text to run OCR.";
        await Task.CompletedTask;
    }

    private async void ExtractText_Click(object sender, RoutedEventArgs e)
    {
        if (_imageBytes is null) return;
        ExtractButton.IsEnabled = false;
        StatusText.Text = "Recognizing text…";
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null)
            {
                StatusText.Text = "Windows OCR language is unavailable. Add an OCR language in Windows Settings.";
                return;
            }

            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(_imageBytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(softwareBitmap);
            var recognizedText = string.Join(Environment.NewLine, result.Lines.Select(line => line.Text));
            ExtractedTextBox.Text = recognizedText;
            StatusText.Text = string.IsNullOrWhiteSpace(recognizedText) ? "No text was found in the image." : $"Text extracted from {_imageName}.";
        }
        catch (Exception ex) { ShowError("Text extraction failed", ex); }
        finally { ExtractButton.IsEnabled = _imageBytes is not null; }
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
