using System.Xml.Linq;
using Selkie.Abstractions;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Tests.Architecture;

public sealed class ProjectBoundaryTests
{
    [Fact]
    public void OnlyTheBoardScreenConsumesTheEntireBoard()
    {
        var screen = typeof(BoardViewModel);
        var constructors = screen.Assembly.GetTypes().Where(type => type != screen && !type.IsNested)
            .SelectMany(type => type.GetConstructors(System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
        Assert.DoesNotContain(constructors.SelectMany(c => c.GetParameters()), p => p.ParameterType == typeof(IBoard));
    }

    [Theory]
    [InlineData("Models", "")]
    [InlineData("Abstractions", "Models")]
    [InlineData("Core", "Abstractions")]
    [InlineData("Persistence", "Abstractions")]
    [InlineData("Codex", "Abstractions")]
    [InlineData("Presentation", "Abstractions")]
    [InlineData("App", "Codex Core Persistence Presentation")]
    public void AllowsOnlyDeclaredLayerReferences(string layer, string expected)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Selkie.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var name = $"Selkie.{layer}";
        var xml = XDocument.Load(Path.Combine(root.FullName, "src", name, $"{name}.csproj"));
        var actual = xml.Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value))
            .Order();
        Assert.Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => $"Selkie.{n}"), actual);
    }

    [Fact]
    public void KeepsWorkflowExecutionAndStructuredResponsesBehindInterfaces()
    {
        foreach (var type in new[] { typeof(AttemptExecution), typeof(AutomaticDelivery) })
        {
            var constructor = Assert.Single(type.GetConstructors());
            Assert.All(constructor.GetParameters(), dependency => Assert.True(dependency.ParameterType.IsInterface));
        }
        var services = Assert.Single(typeof(Board).GetConstructors()).GetParameters();
        Assert.Contains(services, p => p.ParameterType == typeof(IAttemptExecution));
        Assert.Contains(services, p => p.ParameterType == typeof(IAutomaticDelivery));
        Assert.Contains(services, p => p.ParameterType == typeof(IAgentResponses));
        Assert.Equal(typeof(Task<IReadOnlyList<ProposedTask>>),
            typeof(IIdeaPlanning).GetMethod(nameof(IBoard.PlanAsync))!.ReturnType);
    }

    [Fact]
    public void KeepsViewModelsAndCoreIndependentOfDesktopAndInfrastructure()
    {
        foreach (var type in new[] { typeof(BoardViewModel), typeof(Board) })
        {
            var dependencies = Assert.Single(type.GetConstructors()).GetParameters();
            Assert.All(dependencies, p => Assert.True(p.ParameterType.IsInterface));
            Assert.DoesNotContain(type.Assembly.GetReferencedAssemblies(), reference =>
                reference.Name is "PresentationFramework" or "PresentationCore" or "WindowsBase"
                    or "Microsoft.EntityFrameworkCore" or "Selkie.Persistence" or "Selkie.Codex");
        }
        Assert.DoesNotContain(typeof(BoardViewModel).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "Selkie.Core");
        Assert.Equal(typeof(ProjectId),
            typeof(IBoardQueries).GetMethod(nameof(IBoard.Tasks))!.GetParameters()[0].ParameterType);
        Assert.Equal(typeof(WorkItemId),
            typeof(ITaskCommands).GetMethod(nameof(IBoard.Accept))!.GetParameters()[0].ParameterType);
        Assert.Equal(typeof(IEnumerable<WorkItemId>),
            typeof(WorkItem).GetMethod(nameof(WorkItem.WithDependencies))!.GetParameters()[0].ParameterType);
        Assert.Equal(typeof(WorkItemId), typeof(WorkItem).GetProperty(nameof(WorkItem.Dependencies))!
            .PropertyType.GetGenericArguments().Single());
        Assert.DoesNotContain(typeof(WorkItem).GetProperties(), property => property.SetMethod?.IsPublic == true);
    }
}
