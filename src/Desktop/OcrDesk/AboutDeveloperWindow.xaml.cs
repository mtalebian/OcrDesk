using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace OcrDesk;

public partial class AboutDeveloperWindow : Window
{
    public AboutDeveloperWindow()
    {
        InitializeComponent();
    }

    private void ProfileLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not open GitHub profile", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
