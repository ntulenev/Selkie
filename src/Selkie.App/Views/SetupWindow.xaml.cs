using System.Windows;
using System.Windows.Controls;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Previews generated files and proposed cards before the project editor is saved.
/// </summary>
public partial class SetupWindow : Window
{
    internal SetupWindow(Window owner, BoardViewModel board)
    {
        InitializeComponent();
        Owner = owner;
        _board = board;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Starter.ItemsSource = Choices(ProjectSetup.Templates);
        Design.ItemsSource = Choices(ProjectSetup.Designs);
        Db.ItemsSource = Choices(ProjectSetup.Databases);
        Auth.ItemsSource = Choices(ProjectSetup.Identity);
        Personal.ItemsSource = Choices(board.Workspace.Blueprints.Keys);
        var editor = board.Editor;
        ShowSetup(editor.Starter ?? new ProjectSetup
        {
            Template = ProjectSetup.Templates.FirstOrDefault(t => t.StartsWith(editor.MainLanguage + " ")) ??
                ProjectSetup.Templates[0], Goal = editor.IdeaText
        });
    }

    private static Choice[] Choices(IEnumerable<string> names) => names.Select(n => new Choice(n, n)).ToArray();

    private void ShowSetup(ProjectSetup setup)
    {
        Starter.SelectedItem = new Choice(setup.Template, setup.Template);
        Design.SelectedItem = new Choice(setup.Architecture, setup.Architecture);
        Db.SelectedItem = new Choice(setup.Database, setup.Database);
        Auth.SelectedItem = new Choice(setup.Authentication, setup.Authentication);
        Goal.Text = setup.Goal;
        Plan.IsChecked = setup.Plan;
        Verify.IsChecked = setup.Verify;
        Client.IsChecked = setup.Frontend;
        Docker.IsChecked = setup.Docker;
    }

    private ProjectSetup Draft()
    {
        var setup = new ProjectSetup
        {
            Template = ((Choice)Starter.SelectedItem).Value, Database = ((Choice)Db.SelectedItem).Value,
            Architecture = ((Choice)Design.SelectedItem).Value, Authentication = ((Choice)Auth.SelectedItem).Value,
            Goal = Goal.Text.Trim(), Docker = Docker.IsChecked == true, Frontend = Client.IsChecked == true,
            Plan = Plan.IsChecked == true, Verify = Verify.IsChecked == true
        };
        setup.Validate();
        return setup;
    }

    private void LoadTemplate(object sender, SelectionChangedEventArgs e)
    {
        if (Personal.SelectedItem is not Choice choice) return;
        TemplateName.Text = choice.Value;
        ShowSetup(_board.Workspace.Blueprints[choice.Value] with { Verify = false });
    }

    private void Store(object sender, RoutedEventArgs e)
    {
        try
        {
            var name = TemplateName.Text.Trim();
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            _board.Workspace.Blueprints[name] = Draft() with { Verify = false };
            _board.SaveLayout();
            Personal.ItemsSource = Choices(_board.Workspace.Blueprints.Keys);
            Notice.Text = "Template saved.";
        }
        catch (ArgumentException ex) { Notice.Text = ex.Message; }
    }

    private void Clear(object sender, RoutedEventArgs e)
    {
        _board.Editor.Starter = null;
        _board.Editor.Languages = new LanguagePlan();
        Close();
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        try
        {
            var setup = Draft();
            _board.Editor.Starter = setup;
            _board.Editor.Languages = new LanguagePlan { Main = setup.Profile() };
            Close();
        }
        catch (ArgumentException ex) { Notice.Text = ex.Message; }
    }

    private readonly BoardViewModel _board;
}
