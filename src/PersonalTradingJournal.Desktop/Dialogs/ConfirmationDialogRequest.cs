namespace PersonalTradingJournal.Desktop.Dialogs;

public sealed record ConfirmationField(string Label, string Value, bool Emphasized = false);

public sealed class ConfirmationDialogRequest
{
    public ConfirmationDialogRequest(
        string title,
        string message,
        string confirmButtonText,
        string cancelButtonText = "Cancel",
        bool isDestructive = false)
    {
        Title = RequireText(title, nameof(title));
        Message = RequireText(message, nameof(message));
        ConfirmButtonText = RequireText(confirmButtonText, nameof(confirmButtonText));
        CancelButtonText = RequireText(cancelButtonText, nameof(cancelButtonText));
        IsDestructive = isDestructive;
    }

    public string Title { get; }

    public string Message { get; }

    public string ConfirmButtonText { get; }

    public string CancelButtonText { get; }

    public bool IsDestructive { get; }

    public IReadOnlyList<ConfirmationField> Fields { get; private init; } = [];

    public static ConfirmationDialogRequest FromFields(string title, string confirmButtonText, IEnumerable<ConfirmationField> fields)
    {
        var rows = Array.AsReadOnly(fields.ToArray());
        var message = string.Join(Environment.NewLine, rows.Select(row => $"{row.Label}  {row.Value}"));
        return new ConfirmationDialogRequest(title, message, confirmButtonText) { Fields = rows };
    }

    private static string RequireText(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value.Trim();
    }
}
