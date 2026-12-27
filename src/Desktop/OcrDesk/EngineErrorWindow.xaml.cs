using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Navigation;

namespace OcrDesk;

public partial class EngineErrorWindow : Window
{
    public EngineErrorWindow(string engineName, string errorMessage, string? setupLinkText, string? setupLinkUri)
    {
        InitializeComponent();
        EngineNameText.Text = engineName;
        ErrorMessageText.Text = errorMessage;

        if (string.IsNullOrWhiteSpace(setupLinkText) || string.IsNullOrWhiteSpace(setupLinkUri)) return;
        var link = new Hyperlink(new Run(setupLinkText)) { NavigateUri = new Uri(setupLinkUri) };
        link.RequestNavigate += SetupLink_RequestNavigate;
        SetupLinkContainer.Inlines.Add(link);
    }

    private void SetupLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not open setup page", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
