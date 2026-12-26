using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PersonalTradingJournal.Application.PeriodReviews;
using PersonalTradingJournal.Desktop.ViewModels.DailyReview;

namespace PersonalTradingJournal.Desktop.ViewModels.PeriodReviews;

/// <summary>Short excerpts from one saved AI report or one current, completed journal. No new interpretation.</summary>
public sealed class ReviewInsightViewModel : ObservableObject
{
    private readonly IReadOnlyList<ReviewText> _ai, _journal;
    private bool _showAnalysis;

    public ReviewInsightViewModel(PeriodReport? report, ReviewPeriodKind kind, string preparedLabel,
        ReviewJournalRow? journal, ICommand fullReportCommand, ICommand openJournalCommand)
    {
        _ai = Excerpt(report, kind);
        _journal = Answers(journal);
        _showAnalysis = _ai.Count > 0;
        Journal = journal;
        PreparedLabel = preparedLabel;
        FullReportCommand = fullReportCommand;
        OpenJournalCommand = openJournalCommand;
        AnalysisCommand = new RelayCommand(() => Select(true));
        JournalCommand = new RelayCommand(() => Select(false));
    }

    public bool HasContent => _ai.Count > 0 || _journal.Count > 0;
    public bool CanSwitch => _ai.Count > 0 && _journal.Count > 0;
    public bool ShowAnalysis => _showAnalysis;
    public bool ShowJournal => !_showAnalysis && _journal.Count > 0;
    public string Title => ShowAnalysis ? "AI analysis" : "From your journal";
    public string PreparedLabel { get; }
    public string JournalLabel => Journal is null ? "" :
        Journal.Source.TradingDate.ToString("ddd dd MMM", CultureInfo.InvariantCulture) + " · " + Journal.AccountLabel;
    public ReviewJournalRow? Journal { get; }
    public IReadOnlyList<ReviewText> Lines => ShowAnalysis ? _ai : _journal;
    public ICommand AnalysisCommand { get; }
    public ICommand JournalCommand { get; }
    public ICommand FullReportCommand { get; }
    public ICommand OpenJournalCommand { get; }

    private void Select(bool analysis)
    {
        if (!CanSwitch || analysis == _showAnalysis) return;
        _showAnalysis = analysis;
        OnPropertyChanged(string.Empty);
    }

    private static ReviewText[] Excerpt(PeriodReport? report, ReviewPeriodKind kind)
    {
        if (report?.Response is not { } response) return [];
        var observation = kind == ReviewPeriodKind.Week ? response.MistakesObserved : response.ProgressVersusPreviousPeriod;
        var finding = observation.InsufficientEvidence ? null : observation.Findings.FirstOrDefault();
        var step = response.ActionPlan.InsufficientEvidence ? null : response.ActionPlan.Steps.FirstOrDefault();
        return [
            new("Observation", finding?.Text ?? "Insufficient evidence for this observation."),
            new("Next step", step?.Action ?? "Insufficient evidence for a next step.")
        ];
    }

    private static ReviewText[] Answers(ReviewJournalRow? journal)
    {
        if (journal is null || journal.Source.IsDraft) return [];
        var answers = journal.Source.Answers;
        return new ReviewText[]
        {
            new("What went well", answers.WentWell),
            new("Next trading day", answers.NextTradingDay),
            new("To improve", answers.NeedsImprovement)
        }.Where(answer => !string.IsNullOrWhiteSpace(answer.Text)).Take(2).ToArray();
    }
}
