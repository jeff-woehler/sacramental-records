using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SacramentalRecords.Domain;

namespace SacramentalRecords.App;

public partial class MergeConflictWindow : Window
{
    private readonly MergePlan _plan;
    private readonly Dictionary<string, int> _personChoices = new();
    private readonly Dictionary<int, Dictionary<string, int>> _sacramentChoices = new();

    public MergeOutcome? Outcome { get; private set; }

    public MergeConflictWindow(MergePlan plan)
    {
        InitializeComponent();
        _plan = plan;
        LegendText.Text = $"Person 1: {Describe(plan.Person1)} — kept.    Person 2: {Describe(plan.Person2)} — removed after merge.";
        BuildPersonSection();
        BuildSacramentSection();
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private static string Describe(Person p)
    {
        var name = string.Join(" ", new[] { p.GivenName, p.MiddleName, p.FamilyName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var parts = new List<string> { name, p.Status.Replace('_', ' ') };
        if (!string.IsNullOrWhiteSpace(p.PdsMemberId)) parts.Add($"PDS {p.PdsMemberId}");
        return string.Join(" · ", parts);
    }

    private void BuildPersonSection()
    {
        AddSectionHeader("PERSON", first: true);
        if (_plan.PersonConflicts.Count == 0)
        {
            ConflictsPanel.Children.Add(Note("No differences between the person records.", new Thickness(4, 4, 0, 0)));
            return;
        }

        ConflictsPanel.Children.Add(BuildTable(["Person 1", "Person 2"], _plan.PersonConflicts, "P", _personChoices));
    }

    private void BuildSacramentSection()
    {
        AddSectionHeader("SACRAMENTS", first: false);
        if (_plan.SacramentGroups.Count == 0)
        {
            ConflictsPanel.Children.Add(Note("Neither person has sacrament records.", new Thickness(4, 4, 0, 0)));
            return;
        }

        for (var i = 0; i < _plan.SacramentGroups.Count; i++)
        {
            var group = _plan.SacramentGroups[i];
            var body = new StackPanel();

            var title = new TextBlock { FontSize = 14, Margin = new Thickness(0, 0, 0, 2) };
            title.Inlines.Add(new System.Windows.Documents.Run(EntryTypeCatalog.Display(group.SacramentType)) { FontWeight = FontWeights.Bold });
            var date = group.Candidates.Select(c => c.Record.SacramentDate).FirstOrDefault(d => d is not null);
            title.Inlines.Add(new System.Windows.Documents.Run($"  {FormatValue(date)}") { Foreground = Res("MutedBrush") });
            title.Inlines.Add(new System.Windows.Documents.Run($"  —  {GroupSummary(group)}") { Foreground = Res("MutedBrush"), FontSize = 12 });
            body.Children.Add(title);

            if (group.Conflicts.Count > 0)
            {
                var choices = new Dictionary<string, int>();
                _sacramentChoices[i] = choices;
                body.Children.Add(BuildTable(group.CandidateLabels, group.Conflicts, $"S{i}", choices));
            }

            ConflictsPanel.Children.Add(new Border
            {
                Background = Res("SurfaceBrush"),
                BorderBrush = Res("LineBrush"),
                BorderThickness = new Thickness(4, 1, 1, 1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 6, 0, 0),
                Child = body
            });
        }
    }

    private static string GroupSummary(SacramentMergeGroup group)
    {
        if (group.Candidates.Count == 1)
            return group.Survivor.PersonIndex == 0 ? "Person 1 only, kept as is" : "Person 2 only, moved to merged person";
        var combined = $"{group.Candidates.Count} records combined into one";
        return group.Conflicts.Count == 0 ? $"{combined} (identical)" : $"{combined}; choose the value to keep";
    }

    private Grid BuildTable(IReadOnlyList<string> columnLabels, IReadOnlyList<FieldConflict> conflicts, string groupPrefix, Dictionary<string, int> choices)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        foreach (var _ in columnLabels)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < columnLabels.Count; c++)
        {
            var header = new TextBlock { Text = columnLabels[c], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentBrush"), Margin = new Thickness(20, 0, 8, 2) };
            Grid.SetColumn(header, c + 1);
            grid.Children.Add(header);
        }

        for (var r = 0; r < conflicts.Count; r++)
        {
            var conflict = conflicts[r];
            var row = r + 1;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var rowLine = new Border { BorderBrush = Res("LineBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Background = r % 2 == 0 ? Brushes.Transparent : Res("SurfaceMutedBrush") };
            Grid.SetRow(rowLine, row);
            Grid.SetColumnSpan(rowLine, columnLabels.Count + 1);
            grid.Children.Add(rowLine);

            var label = new TextBlock { Text = conflict.Label, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 3, 8, 3), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetRow(label, row);
            grid.Children.Add(label);

            choices[conflict.FieldName] = conflict.DefaultIndex;
            for (var c = 0; c < conflict.Values.Count; c++)
            {
                var index = c;
                var value = conflict.Values[c];
                var text = new TextBlock { Text = FormatValue(value), FontSize = 13, TextWrapping = TextWrapping.Wrap };
                if (MergeService.IsEmpty(value))
                {
                    text.Foreground = Res("MutedBrush");
                    text.FontStyle = FontStyles.Italic;
                }

                var radio = new RadioButton
                {
                    GroupName = $"{groupPrefix}_{conflict.FieldName}",
                    Content = text,
                    IsChecked = index == conflict.DefaultIndex,
                    VerticalContentAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 8, 3),
                    ToolTip = FormatValue(value)
                };
                radio.Checked += (_, _) => choices[conflict.FieldName] = index;
                Grid.SetRow(radio, row);
                Grid.SetColumn(radio, c + 1);
                grid.Children.Add(radio);
            }
        }

        return grid;
    }

    private void AddSectionHeader(string text, bool first)
    {
        ConflictsPanel.Children.Add(new Border
        {
            Background = Res("AccentBrush"),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, first ? 0 : 14, 0, 2),
            Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White }
        });
    }

    private TextBlock Note(string text, Thickness margin) =>
        new() { Text = text, FontSize = 12, Foreground = Res("MutedBrush"), Margin = margin };

    private static string FormatValue(object? value) => value switch
    {
        null => "(empty)",
        string s when string.IsNullOrWhiteSpace(s) => "(empty)",
        DateOnly d => d.ToString("yyyy-MM-dd"),
        bool b => b ? "Yes" : "No",
        _ => value.ToString() ?? "(empty)"
    };

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Merge_Click(object sender, RoutedEventArgs e)
    {
        var sacramentChoices = _sacramentChoices.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyDictionary<string, int>)kvp.Value);
        Outcome = MergeService.Resolve(_plan, _personChoices, sacramentChoices);
        DialogResult = true;
        Close();
    }
}
