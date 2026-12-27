using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PersonalTradingJournal.Desktop.Tests.Resources;

public sealed class EntityActionResourceTests
{
    private static readonly string[] RequiredControlKeys =
    [
        "PtjDangerButtonStyle",
        "PtjIconButtonStyle",
        "PtjOverflowButtonStyle",
        "PtjEntityActionButtonStyle",
        "PtjEntityActionMenuStyle",
        "PtjEntityActionMenuItemStyle",
        "PtjEntityActionMenuSeparatorStyle",
        "PtjLifecycleMenuItemStyle",
        "PtjDeleteMenuItemStyle",
        "PtjDetailLabelTextStyle",
        "PtjDetailValueTextStyle",
        "PtjStatusBadgeStyle",
        "PtjActiveStatusTextStyle",
        "PtjInactiveStatusTextStyle",
    ];

    private static readonly string[] RequiredIconKeys =
    [
        "PtjIconView",
        "PtjIconEdit",
        "PtjIconMore",
        "PtjIconDelete",
        "PtjIconActivate",
        "PtjIconDeactivate",
    ];

    [Fact]
    public void SharedEntityActionAndDetailResourcesAreCentralized()
    {
        string controls = ReadDesktopFile("Resources", "Controls.xaml");
        string icons = ReadDesktopFile("Resources", "Icons.xaml");

        foreach (string key in RequiredControlKeys)
        {
            Assert.Contains($"x:Key=\"{key}\"", controls, StringComparison.Ordinal);
        }

        foreach (string key in RequiredIconKeys)
        {
            Assert.Contains($"x:Key=\"{key}\"", icons, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DeleteAndLifecycleActionsUseDifferentSemanticBrushes()
    {
        string controls = ReadDesktopFile("Resources", "Controls.xaml");

        Assert.Matches(
            new Regex(
                "PtjDeleteMenuItemStyle[\\s\\S]*?PtjDangerBrush",
                RegexOptions.CultureInvariant),
            controls);
        Assert.Matches(
            new Regex(
                "PtjLifecycleMenuItemStyle[\\s\\S]*?PtjTextSecondaryBrush",
                RegexOptions.CultureInvariant),
            controls);
    }

    [Fact]
    public void SharedEntityActionMenuSupportsMenuItemsAndSeparatorsByType()
    {
        string controls = ReadDesktopFile("Resources", "Controls.xaml");
        XDocument document = XDocument.Parse(controls);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement menuStyle = document
            .Descendants(presentation + "Style")
            .Single(element =>
                (string?)element.Attribute(x + "Key") == "PtjEntityActionMenuStyle");

        Assert.DoesNotContain(
            menuStyle.Elements(presentation + "Setter"),
            setter => (string?)setter.Attribute("Property") == "ItemContainerStyle");

        XElement resources = Assert.Single(
            menuStyle.Elements(presentation + "Style.Resources"));
        XElement menuItemStyle = Assert.Single(
            resources.Elements(presentation + "Style"),
            style => (string?)style.Attribute("TargetType") == "{x:Type MenuItem}");
        XElement separatorStyle = Assert.Single(
            resources.Elements(presentation + "Style"),
            style => (string?)style.Attribute("TargetType") == "{x:Type Separator}");

        Assert.Equal(
            "{StaticResource PtjEntityActionMenuItemStyle}",
            (string?)menuItemStyle.Attribute("BasedOn"));
        Assert.Equal(
            "{StaticResource PtjEntityActionMenuSeparatorStyle}",
            (string?)separatorStyle.Attribute("BasedOn"));
    }

    [Fact]
    public void SharedActionAndDialogXamlContainNoHardcodedColors()
    {
        string controls = ReadDesktopFile("Resources", "Controls.xaml");
        string dialog = ReadDesktopFile("Dialogs", "PtjDialogWindow.xaml");

        Assert.DoesNotMatch("#[0-9A-Fa-f]{3,8}", controls);
        Assert.DoesNotMatch("#[0-9A-Fa-f]{3,8}", dialog);
    }

    [Fact]
    public void ConfirmationDialogDefaultsKeyboardFocusToCancel()
    {
        string dialog = ReadDesktopFile("Dialogs", "PtjDialogWindow.xaml");

        Assert.Contains("IsCancel=\"True\"", dialog, StringComparison.Ordinal);
        Assert.Contains("IsDefault=\"True\"", dialog, StringComparison.Ordinal);
        Assert.Contains("PtjDangerButtonStyle", ReadDesktopFile(
            "Dialogs",
            "PtjDialogWindow.xaml.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void OverflowBehaviorProvidesAnAccessibleDefaultName()
    {
        string behavior = ReadDesktopFile(
            "Interactions",
            "EntityActionMenu.cs");

        Assert.Contains(
            "AutomationProperties.SetName(button, \"More actions\")",
            behavior,
            StringComparison.Ordinal);
        Assert.Contains(
            "button.ToolTip ??= \"More actions\"",
            behavior,
            StringComparison.Ordinal);
    }

    [Fact]
    public void InstrumentsViewUsesSharedLifecycleActionsAndContainsNoHardcodedColors()
    {
        string view = ReadDesktopFile("Views", "Instruments", "InstrumentsView.xaml");

        Assert.Contains("ViewInstrumentCommand", view, StringComparison.Ordinal);
        Assert.Contains("EditInstrumentCommand", view, StringComparison.Ordinal);
        Assert.Contains("DeleteInstrumentCommand", view, StringComparison.Ordinal);
        Assert.Contains("PtjEntityActionMenuStyle", view, StringComparison.Ordinal);
        Assert.Contains("PtjDeleteMenuItemStyle", view, StringComparison.Ordinal);
        Assert.Contains("EditPointValuePreview", view, StringComparison.Ordinal);
        Assert.DoesNotMatch("#[0-9A-Fa-f]{3,8}", view);
    }

    [Fact]
    public void InstrumentsTableProtectsActionsAndKeepsDisplayNameFlexible()
    {
        string view = ReadDesktopFile("Views", "Instruments", "InstrumentsView.xaml");

        Assert.Equal(2, Regex.Matches(view, "<ColumnDefinition Width=\"144\" />").Count);
        Assert.Equal(2, Regex.Matches(view, "<ColumnDefinition Width=\"1.8\\*\" />").Count);
        Assert.Equal(2, Regex.Matches(view, "<ColumnDefinition Width=\"1.2\\*\" />").Count);
        Assert.Contains("Text=\"Actions\"", view, StringComparison.Ordinal);
        Assert.Contains("MinWidth=\"1120\"", view, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"InstrumentTableScroll\" HorizontalScrollBarVisibility=\"Auto\"", view, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryThreeDotDeclarationUsesSharedStyleAndAnExplicitlyCoveredToggleImplementation()
    {
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var counts = new Dictionary<string, int>();
        string root = Path.Combine(FindRepositoryRoot(), "src", "PersonalTradingJournal.Desktop", "Views");
        foreach (string file in Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories))
        {
            var document = XDocument.Load(file);
            foreach (var icon in document.Descendants(wpf + "Path").Where(p => (string?)p.Attribute("Data") == "{StaticResource PtjIconMore}"))
            {
                var button = icon.Ancestors(wpf + "Button").First();
                Assert.Equal("{StaticResource PtjOverflowButtonStyle}", (string?)button.Attribute("Style"));
                foreach (string property in new[] { "Background", "Foreground", "BorderBrush", "Template" })
                {
                    Assert.Null(button.Attribute(property));
                    Assert.Null(button.Element(wpf + $"Button.{property}"));
                }
                Assert.StartsWith("{Binding Foreground,", (string?)icon.Attribute("Fill"));
                Assert.NotNull(button.Attributes().SingleOrDefault(a => a.Name.LocalName == "AutomationProperties.Name"));
                string name = Path.GetFileName(file);
                counts[name] = counts.GetValueOrDefault(name) + 1;
                if (name == "NotebookWorkspaceView.xaml")
                    Assert.Contains((string?)button.Attribute("Click"), new[] { "ToggleOverflowMenu", "OpenTagMenu" });
                else
                    Assert.Equal("True", (string?)button.Attributes().Single(a => a.Name.LocalName == "EntityActionMenu.OpensContextMenu").Value);
            }
        }
        Assert.Equal(new[] { "AccountsView.xaml", "InstrumentsView.xaml", "NotebookWorkspaceView.xaml", "PeriodReviewView.xaml", "TradesView.xaml", "TradingMistakesView.xaml", "TradingSetupsView.xaml" }, counts.Keys.Order());
        Assert.All(counts, entry => Assert.Equal(entry.Key == "PeriodReviewView.xaml" ? 1 : 2, entry.Value));
        Assert.Equal(counts.Values.Sum(), Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Descendants(wpf + "Button"))
            .Count(button => (string?)button.Attribute("Style") == "{StaticResource PtjOverflowButtonStyle}"));
    }

    [Fact]
    public void TradingSetupsViewUsesSharedActionsFormsAndCorrectedMixedMenuPattern()
    {
        string view = ReadDesktopFile("Views", "Setups", "TradingSetupsView.xaml");

        Assert.Contains("ViewCommand", view, StringComparison.Ordinal);
        Assert.Contains("EditCommand", view, StringComparison.Ordinal);
        Assert.Contains("DeleteCommand", view, StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleActiveCommand", view, StringComparison.Ordinal);
        Assert.Contains("PtjEntityActionMenuStyle", view, StringComparison.Ordinal);
        Assert.Contains("PtjEntityActionMenuSeparatorStyle", view, StringComparison.Ordinal);
        Assert.Contains("PtjDeleteMenuItemStyle", view, StringComparison.Ordinal);
        Assert.Contains("FormValidation.IsInvalid=\"{Binding InvalidName}\"", view,
            StringComparison.Ordinal);
        Assert.DoesNotMatch("#[0-9A-Fa-f]{3,8}", view);
    }

    [Fact]
    public void TradingMistakesViewUsesSharedActionsFormsAndCorrectedMixedMenuPattern()
    {
        string view = ReadDesktopFile("Views", "Mistakes", "TradingMistakesView.xaml");

        Assert.Contains("ViewCommand", view, StringComparison.Ordinal);
        Assert.Contains("EditCommand", view, StringComparison.Ordinal);
        Assert.Contains("DeleteCommand", view, StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleActiveCommand", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Header=\"Activate\"", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Header=\"Deactivate\"", view, StringComparison.Ordinal);
        Assert.Contains("PtjEntityActionMenuStyle", view, StringComparison.Ordinal);
        Assert.Contains("PtjEntityActionMenuSeparatorStyle", view, StringComparison.Ordinal);
        Assert.Contains("PtjDeleteMenuItemStyle", view, StringComparison.Ordinal);
        Assert.Contains("FormValidation.IsInvalid=\"{Binding InvalidName}\"", view,
            StringComparison.Ordinal);
        Assert.DoesNotMatch("#[0-9A-Fa-f]{3,8}", view);
    }

    [Fact]
    public void NamedActionsAcrossWorkspacesUseTheirSharedSemanticRoleWithoutLocalColors()
    {
        string desktop = Path.Combine(FindRepositoryRoot(), "src", "PersonalTradingJournal.Desktop");
        int checkedActions = 0;
        foreach (string file in Directory.EnumerateFiles(desktop, "*.xaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            foreach (var element in XDocument.Load(file).Descendants()
                .Where(e => e.Name.LocalName is "Button" or "MenuItem"))
            {
                string label = ((string?)element.Attribute("Content") ?? (string?)element.Attribute("Header") ?? "").TrimStart('_');
                var role = Regex.Match(label, @"^(Close|View|Edit|Remove|Cancel)(?: |$)");
                // An icon-only Refresh button still exposes its role through its command.
                bool refresh = element.Name.LocalName == "Button" && (label.StartsWith("Refresh", StringComparison.Ordinal) ||
                    ((string?)element.Attribute("Command"))?.StartsWith("{Binding Refresh", StringComparison.Ordinal) == true);
                if (!role.Success && !refresh) continue;
                string expected = refresh ? "PtjWorkspaceRefreshButtonStyle" : $"Ptj{role.Groups[1].Value}{element.Name.LocalName}Style";
                string style = (string?)element.Attribute("Style") ??
                    (string?)element.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith(".Style"))?
                        .Elements().Single().Attribute("BasedOn") ?? "";
                Assert.Contains(expected, style, StringComparison.Ordinal);
                foreach (string property in new[] { "Background", "Foreground", "BorderBrush" })
                    Assert.Null(element.Attribute(property));
                checkedActions++;
            }
        }
        Assert.True(checkedActions >= 80, $"Only {checkedActions} action occurrences were checked.");
    }

    private static string ReadDesktopFile(params string[] segments) =>
        File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src",
            "PersonalTradingJournal.Desktop",
            Path.Combine(segments)));

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PersonalTradingJournal.sln")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
