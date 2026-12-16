using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using PersonalTradingJournal.Application.Common.Storage;

namespace PersonalTradingJournal.Desktop.ViewModels.Journals;

public sealed record JournalTemplate(string Name, string Questions);

/// <summary>One local preference set shared by Journal and Calendar. Never stores editor content.</summary>
public sealed class JournalPreferences : ObservableObject
{
    private sealed record Settings(bool AutoSave, JournalTemplate[] Templates);
    private readonly string? _file;
    private Settings _settings;
    private string? _error;

    public JournalPreferences(IApplicationPaths? paths = null)
    {
        _settings = new(paths is not null, []);
        if (paths is null) return;
        // Restore swaps the whole database directory. Keep this local choice across restores.
        _file = Path.Combine(Path.TrimEndingDirectorySeparator(paths.DataDirectory) + ".Preferences", "journal-preferences.json");
        if (!File.Exists(_file)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_file));
            if (saved?.Templates is null || saved.Templates.Any(t => t is null ||
                string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Questions)))
                throw new InvalidDataException();
            _settings = saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            _settings = new(false, []);
            _error = "Journal preferences could not be read. Auto-save is off.";
        }
    }

    public bool AutoSave => _settings.AutoSave;
    public IReadOnlyList<JournalTemplate> Templates => _settings.Templates;
    public string? Error { get => _error; private set => SetProperty(ref _error, value); }

    public bool SetAutoSave(bool enabled)
    {
        if (Save(_settings with { AutoSave = enabled })) return true;
        // A failed preference write must never keep saving content against the user's choice.
        if (!enabled)
        {
            _settings = _settings with { AutoSave = false };
            Error = "Auto-save is off for this session. The setting could not be saved.";
            OnPropertyChanged(nameof(AutoSave));
        }
        return false;
    }

    public bool SetTemplate(string name, string? questions)
    {
        var templates = Templates.Where(t => !string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (questions is not null) templates.Add(new(name, questions));
        return Save(_settings with { Templates = templates.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToArray() });
    }

    private bool Save(Settings settings)
    {
        if (_file is not null)
        {
            string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.WriteAllText(temp, JsonSerializer.Serialize(settings));
                File.Move(temp, _file, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Error = "Journal preferences could not be saved. Check access to the data folder.";
                return false;
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        bool templatesChanged = _settings.Templates != settings.Templates;
        _settings = settings;
        Error = null;
        OnPropertyChanged(nameof(AutoSave));
        if (templatesChanged) OnPropertyChanged(nameof(Templates));
        return true;
    }
}
