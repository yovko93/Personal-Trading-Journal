using System.Globalization;
using System.IO;
using PersonalTradingJournal.Application.Imports;
using PersonalTradingJournal.Application.Imports.Tradovate;
using PersonalTradingJournal.Desktop.Dialogs;

namespace PersonalTradingJournal.Desktop.ViewModels.Import;

public sealed partial class ImportViewModel
{
    private ConfirmationDialogRequest ImportConfirmation(string title, ImportAccountOption account,
        string file, ImportImpact impact, IEnumerable<string> proposals, TradovateVerifiedCosts? verified = null)
    {
        // Filters and the current page affect only the visible rows, never the approved set.
        var additions = _rows.Where(r => r.Change?.Action == ImportAction.New).ToArray();
        int duplicates = impact.Rows.Count(c => c.Action == ImportAction.Duplicate);
        var updates = impact.Rows.Where(c => c.Action == ImportAction.Enrich).ToArray();
        var fields = new List<ConfirmationField>
        {
            new("Account", account.DisplayText, true),
            new("New trades", additions.Length.ToString(CultureInfo.InvariantCulture) +
                (duplicates == 0 ? "" : $"  ·  Skip {duplicates} {(duplicates == 1 ? "duplicate" : "duplicates")}"))
        };

        foreach (var group in additions.GroupBy(r => r.Currency))
        {
            bool net = group.All(r => r.Net.HasValue);
            if (!net && group.Any(r => !r.Gross.HasValue))
            {
                fields.Add(new("P&L", "Unavailable"));
                continue;
            }

            var results = group.Select(r => net ? r.Net!.Value : r.Gross!.Value).ToArray();
            string Amount(decimal value) => value.ToString("#,0.00##########################", CultureInfo.InvariantCulture) + " " + group.Key;
            fields.Add(new(net ? "Net P&L" : "Gross P&L", Amount(results.Sum()), true));
            fields.Add(new("Profit", Amount(results.Where(x => x > 0).Sum())));
            fields.Add(new("Loss", Amount(results.Where(x => x < 0).Sum())));
            fields.Add(net
                ? new("Costs", Amount(group.Sum(r => r.Gross!.Value - r.Net!.Value)) + " included")
                : new("Costs", "Unknown · Net P&L unavailable"));
        }

        if (updates.Length > 0)
            fields.Add(new("Cost updates", FormattableString.Invariant(
                $"{updates.Length} existing {(updates.Length == 1 ? "trade" : "trades")} · {updates.Sum(c => c.AdditionalCosts):N2} USD"), true));

        string[] names = verified is null ? [file] : [file, _fillsFileName!, _cashFileName!];
        fields.Add(new(names.Length == 1 ? "File" : "Files", string.Join(Environment.NewLine, names.Select(Path.GetFileName))));
        foreach (string proposal in proposals)
            fields.Add(new("Create instrument", proposal));
        if (verified?.ExcludedFills.Count > 0)
            fields.Add(new("Excluded fills", ExcludedFillsNotice(verified)));
        if (impact.HasOtherProvider)
            fields.Add(new("Check overlap", "This account has imports from another provider. Overlapping trades may count twice.", true));

        return ConfirmationDialogRequest.FromFields(title, "Import Trades", fields);
    }
}
