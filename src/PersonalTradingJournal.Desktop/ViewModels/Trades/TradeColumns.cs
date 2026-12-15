using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PersonalTradingJournal.Desktop.ViewModels.Trades;

public sealed class TradeColumn(string key, string label, int width) : ObservableObject
{
    internal string Key => key;
    public string Label => label;
    internal int MinimumWidth => IsVisible ? width : 0;
    public GridLength Width => IsVisible ? new(width, GridUnitType.Star) : new(0);
    private bool _visible = true;
    public bool IsVisible
    {
        get => _visible;
        set
        {
            if (SetProperty(ref _visible, value)) OnPropertyChanged(nameof(Width));
        }
    }
}

public sealed class TradeColumns : ObservableObject
{
    private readonly string? _file;
    private bool _resetting;
    private string? _warning;
    public string? Warning { get => _warning; private set => SetProperty(ref _warning, value); }

    public TradeColumn Opened { get; } = new("opened", "Opened", 94);
    public TradeColumn Account { get; } = new("account", "Account", 78);
    public TradeColumn Entry { get; } = new("entry", "Entry", 70);
    public TradeColumn Exit { get; } = new("exit", "Exit", 70);
    public TradeColumn Size { get; } = new("size", "Size", 52);
    public TradeColumn Duration { get; } = new("duration", "Duration", 70);
    public TradeColumn RMultiple { get; } = new("rMultiple", "R-Multiple", 68);
    public TradeColumn Profit { get; } = new("profit", "Net P&L", 134);
    public IReadOnlyList<TradeColumn> Options { get; }
    public IRelayCommand ResetCommand { get; }

    // Keep instrument identity and actions available even when every optional field is hidden.
    public double MinimumWidth => 28 + 92 + 132 + Options.Sum(column => column.MinimumWidth);

    public TradeColumns(string? directory)
    {
        Options = [Opened, Account, Entry, Exit, Size, Duration, RMultiple, Profit];
        ResetCommand = new RelayCommand(() =>
        {
            _resetting = true;
            foreach (var column in Options) column.IsVisible = true;
            _resetting = false;
            Save();
        });

        if (directory != null)
        {
            _file = Path.Combine(directory, "trade-columns.json");
            try
            {
                if (File.Exists(_file))
                {
                    var hidden = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_file)) ?? [];
                    foreach (var column in Options) column.IsVisible = !hidden.Contains(column.Key);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Warning = "Could not read column settings. Showing all columns.";
            }
        }

        foreach (var column in Options)
            column.PropertyChanged += (_, e) =>
            {
                if (!_resetting && e.PropertyName == nameof(TradeColumn.IsVisible)) Save();
            };
    }

    private void Save()
    {
        OnPropertyChanged(nameof(MinimumWidth));
        if (_file == null) return;
        var temp = $"{_file}.{Guid.NewGuid():N}.tmp";
        try
        {
            var hidden = Options.Where(c => !c.IsVisible).Select(c => c.Key).ToArray();
            File.WriteAllText(temp, JsonSerializer.Serialize(hidden));
            File.Move(temp, _file, overwrite: true);
            Warning = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warning = "Column changes apply to this session only. Could not save settings.";
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }
}
