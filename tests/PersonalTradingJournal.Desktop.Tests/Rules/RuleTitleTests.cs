using PersonalTradingJournal.Application.Rules;
using PersonalTradingJournal.Desktop.ViewModels.Rules;
namespace PersonalTradingJournal.Desktop.Tests.Rules;
public sealed class RuleTitleTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("99", true)]
    [InlineData("100", true)]
    [InlineData("101", false)]
    public async Task TitleLengthIsValidatedOutsideTheTextFieldForCreateAndEdit(string value, bool valid)
    {
        string name = int.TryParse(value, out int length) ? new string('x', length) : value;
        var store = new TitleMemoryStore(); var clock = new FeedbackClock(); var f = new RulesFixture(clock, store);
        await store.SaveAsync(null, "Existing", 0); await f.Vm.ActivateAsync();
        foreach (bool edit in new[] { false, true })
        {
            f.Vm.ModifyTitleCommand.Execute(null);
            if (edit) f.Vm.EditTitleCommand.Execute(f.Vm.Titles[0]);
            var before = (await store.ReadAsync()).ToArray(); f.Vm.TitleName = name;
            await f.Vm.SaveTitleCommand.ExecuteAsync(null);
            if (valid)
            {
                Assert.False(f.Vm.IsTitleEditorOpen); Assert.Empty(f.Vm.TitleName);
                Assert.Contains(await store.ReadAsync(), t => t.Name == name);
                Assert.Equal("Title saved.", f.Vm.Message);
                clock.Advance(4); Assert.True(f.Vm.HasMessage);
                clock.Advance(1); await f.Vm.FeedbackExpiryTask; Assert.False(f.Vm.HasMessage);
            }
            else
            {
                Assert.True(f.Vm.IsTitleEditorOpen); Assert.Equal(name, f.Vm.TitleName);
                Assert.Equal(RuleFeedbackKind.Error, f.Vm.FeedbackKind); Assert.Contains("1–100", f.Vm.Message);
                Assert.Equal(before, await store.ReadAsync());
                f.Dialogs.ConfirmationResult = true; f.Vm.CloseTitlesCommand.Execute(null);
            }
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FailedSaveRetainsTheOpenCreateOrEditDraft(bool edit, bool conflict)
    {
        var store = new TitleMemoryStore(); await store.SaveAsync(null, "Existing", 0);
        var f = new RulesFixture(titles: store); await f.Vm.ActivateAsync();
        f.Vm.ModifyTitleCommand.Execute(null);
        if (edit) f.Vm.EditTitleCommand.Execute(f.Vm.Titles.Single());
        f.Vm.TitleName = "Retain this draft"; store.FailSave = !conflict; store.Conflict = conflict;
        await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsTitleEditorOpen); Assert.Equal("Retain this draft", f.Vm.TitleName);
        Assert.Equal(RuleFeedbackKind.Error, f.Vm.FeedbackKind);
        Assert.Equal("Existing", Assert.Single(await store.ReadAsync()).Name);
        store.FailSave = store.Conflict = false;
        await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsTitleEditorOpen); Assert.Empty(f.Vm.TitleName);
    }

    [Fact]
    public async Task LegacyLongTitleIsReadableAndCannotBeSilentlyTruncatedOrResaved()
    {
        var store = new TitleMemoryStore(); string legacy = new('L', 150);
        await store.SaveAsync(null, legacy, 0); var f = new RulesFixture(titles: store);
        await f.Vm.ActivateAsync(); f.Vm.EditTitleCommand.Execute(f.Vm.Titles.Single());
        Assert.True(f.Vm.IsTitleEditorOpen); Assert.Equal(legacy, f.Vm.TitleName);
        await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.True(f.Vm.IsTitleEditorOpen); Assert.Equal(legacy, f.Vm.TitleName);
        Assert.Equal(legacy, Assert.Single(await store.ReadAsync()).Name);
        f.Vm.TitleName = "Shortened intentionally"; await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.False(f.Vm.IsTitleEditorOpen); Assert.Equal("Shortened intentionally", f.Vm.Titles.Single().Name);
    }

    [Fact]
    public async Task RuleEditCannotBypassAnUnsavedTitleDraftOnTheAlreadySelectedRow()
    {
        var f = new RulesFixture(titles: new TitleMemoryStore()); var id = f.Data.Seed(1);
        await f.Open(id); f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "Unsaved title";
        await f.Vm.EditRowCommand.ExecuteAsync(f.Vm.Rules.Single());
        Assert.True(f.Vm.IsTitleEditorOpen); Assert.False(f.Vm.IsEditing); Assert.Equal("Unsaved title", f.Vm.TitleName);
        f.Dialogs.ConfirmationResult = true;
        await f.Vm.EditRowCommand.ExecuteAsync(f.Vm.Rules.Single());
        Assert.False(f.Vm.IsTitleEditorOpen); Assert.True(f.Vm.IsEditing); Assert.Empty(f.Vm.TitleName);
    }

    [Fact]
    public async Task TitlesCrudValidationCancelAndFeedbackNeverMutateRules()
    {
        var store = new TitleMemoryStore(); var clock = new FeedbackClock(); var f = new RulesFixture(clock, store);
        f.Data.Seed(1); await f.Vm.ActivateAsync(); var rules = f.Data.Rows.ToArray();
        Assert.False(f.Vm.HasMessage);
        f.Vm.ModifyTitleCommand.Execute(null); Assert.True(f.Vm.IsTitleEditorOpen);
        await f.Vm.SaveTitleCommand.ExecuteAsync(null); Assert.Equal(RuleFeedbackKind.Error, f.Vm.FeedbackKind);
        clock.Advance(10); Assert.True(f.Vm.HasMessage);
        f.Vm.TitleName = "First"; await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.Equal(RuleFeedbackKind.Success, f.Vm.FeedbackKind);
        clock.Advance(4); Assert.True(f.Vm.HasMessage);
        var old = f.Vm.FeedbackExpiryTask;
        f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "Second"; await f.Vm.SaveTitleCommand.ExecuteAsync(null); await old;
        clock.Advance(1); Assert.True(f.Vm.HasMessage);
        clock.Advance(4); await f.Vm.FeedbackExpiryTask; Assert.False(f.Vm.HasMessage);
        var first = f.Vm.Titles[0]; f.Vm.EditTitleCommand.Execute(first);
        f.Vm.TitleName = "Edited"; await f.Vm.SaveTitleCommand.ExecuteAsync(null);
        Assert.Equal(first.Id, f.Vm.Titles[0].Id); Assert.Equal("Edited", f.Vm.Titles[0].Name);
        f.Vm.ModifyTitleCommand.Execute(null); f.Vm.TitleName = "Discard"; f.Vm.CloseTitlesCommand.Execute(null); Assert.True(f.Vm.IsTitleEditorOpen);
        f.Dialogs.ConfirmationResult = true; f.Vm.CloseTitlesCommand.Execute(null); Assert.False(f.Vm.IsTitleEditorOpen);
        Assert.Equal(new[] { "Edited", "Second" }, f.Vm.Titles.Select(t => t.Name));
        f.Vm.ModifyTitleCommand.Execute(null); await f.Vm.DeleteTitleCommand.ExecuteAsync(f.Vm.Titles[0]);
        Assert.Equal("Second", Assert.Single(f.Vm.Titles).Name);
        Assert.Equal(rules, f.Data.Rows);
        f.Vm.Deactivate(); clock.Advance(5); await f.Vm.FeedbackExpiryTask; Assert.False(f.Vm.HasMessage);
        await f.Vm.ActivateAsync(); Assert.Equal("Second", Assert.Single(f.Vm.Titles).Name); Assert.False(f.Vm.HasMessage);
    }
    [Fact]
    public async Task CreateCancelGuardsDraftThenClearsItWithoutWriting()
    {
        var f = new RulesFixture(); await f.Vm.ActivateAsync(); f.Vm.CreateCommand.Execute(null); f.Fill();
        f.Vm.CancelEditCommand.Execute(null); Assert.True(f.Vm.IsEditing);
        f.Dialogs.ConfirmationResult = true; f.Vm.CancelEditCommand.Execute(null);
        Assert.False(f.Vm.IsEditing); Assert.All(f.Vm.Fields, x => Assert.Empty(x.Text)); Assert.Empty(f.Data.Rows);
    }
}
internal sealed class TitleMemoryStore : IRuleTitleStore
{
    private readonly List<RuleTitle> _rows = [];
    public bool FailSave { get; set; }
    public bool Conflict { get; set; }
    public Task<IReadOnlyList<RuleTitle>> ReadAsync(CancellationToken token = default) => Task.FromResult<IReadOnlyList<RuleTitle>>(_rows.ToArray());
    public Task<bool> SaveAsync(Guid? id, string? name, int expectedVersion, CancellationToken token = default)
    {
        if (FailSave) throw new IOException("Synthetic title write failure");
        if (Conflict) return Task.FromResult(false);
        if (id is null) _rows.Add(new(Guid.NewGuid(), name!, _rows.Count + 1, 1));
        else
        {
            int index = _rows.FindIndex(t => t.Id == id && t.Version == expectedVersion); if (index < 0) return Task.FromResult(false);
            if (name is null) _rows.RemoveAt(index); else _rows[index] = _rows[index] with { Name = name, Version = expectedVersion + 1 };
        }
        return Task.FromResult(true);
    }
}
