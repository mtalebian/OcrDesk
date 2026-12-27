using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace OcrDesk;

public partial class ImageViewerWindow : Window
{
    public ImageViewerWindow(BitmapSource image)
    {
        InitializeComponent();
        FullScreenImage.Source = image;
        Loaded += (_, _) => Focus();
    }

    private void Viewer_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void Viewer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => Close();
}
