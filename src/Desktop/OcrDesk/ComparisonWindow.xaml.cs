using System.Windows;
using System.Windows.Controls;

namespace OcrDesk;

public partial class ComparisonWindow : Window
{
    internal ComparisonWindow(IEnumerable<OcrComparisonResult> results)
    {
        InitializeComponent();
        foreach (var result in results)
        {
            var (textBox, statusText) = result.Engine switch
            {
                "Windows OCR" => (WindowsText, WindowsStatus),
                "Tesseract 5" => (TesseractText, TesseractStatus),
                "RapidOCR" => (RapidText, RapidStatus),
                "PaddleOCR" => (PaddleText, PaddleStatus),
                _ => ((TextBox?)null, (TextBlock?)null)
            };
            if (textBox is null || statusText is null) continue;

            if (result.Error is null)
            {
                textBox.Text = string.IsNullOrWhiteSpace(result.Text) ? "No text recognized." : result.Text;
                statusText.Text = "Completed";
            }
            else
            {
                textBox.Text = result.Error;
                textBox.Foreground = System.Windows.Media.Brushes.DarkRed;
                statusText.Text = "Unavailable";
                statusText.Foreground = System.Windows.Media.Brushes.DarkRed;
            }
        }
    }
}
