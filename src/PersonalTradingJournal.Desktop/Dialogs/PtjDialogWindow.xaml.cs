using System.Windows;

namespace PersonalTradingJournal.Desktop.Dialogs;

public partial class PtjDialogWindow : Window
{
    private readonly bool _isConfirmation;

    public PtjDialogWindow(ConfirmationDialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        InitializeComponent();
        _isConfirmation = true;
        ConfigureCommonContent(request.Title, request.Message);
        if (request.Fields.Count > 0)
        {
            Width = Math.Min(MaxWidth, SystemParameters.WorkArea.Width);
            DialogMessage.Visibility = Visibility.Collapsed;
            FieldScroller.MaxHeight = Math.Clamp(SystemParameters.WorkArea.Height - 220, 100, 460);
            FieldScroller.Visibility = Visibility.Visible;
            DialogFields.ItemsSource = request.Fields;
        }

        CancelButton.Content = request.CancelButtonText;
        PrimaryButton.Content = request.ConfirmButtonText;
        string action = request.ConfirmButtonText.Split(' ', 2)[0];
        PrimaryButton.Style = (Style)FindResource(action switch
        {
            "Close" => "PtjCloseButtonStyle",
            "View" => "PtjViewButtonStyle",
            "Edit" => "PtjEditButtonStyle",
            "Remove" => "PtjRemoveButtonStyle",
            "Cancel" => "PtjCancelButtonStyle",
            _ => request.IsDestructive ? "PtjDangerButtonStyle" : "PtjPrimaryButtonStyle"
        });
    }

    public PtjDialogWindow(InformationDialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        InitializeComponent();
        ConfigureCommonContent(request.Title, request.Message);
        CancelButton.Visibility = Visibility.Collapsed;
        CancelButton.IsDefault = false;
        PrimaryButton.Content = request.CloseButtonText;
        PrimaryButton.IsCancel = true;
        PrimaryButton.IsDefault = true;
        PrimaryButton.Style = (Style)FindResource("PtjCloseButtonStyle");
    }

    private void ConfigureCommonContent(string title, string message)
    {
        Title = title;
        DialogTitle.Text = title;
        DialogMessage.Text = message;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) =>
        DialogResult = false;

    private void PrimaryButton_Click(object sender, RoutedEventArgs e) =>
        DialogResult = _isConfirmation;
}
