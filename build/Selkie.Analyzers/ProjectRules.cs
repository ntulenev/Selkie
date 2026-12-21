using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Selkie.Analyzers;

/// <summary>
/// Enforces source conventions across hand-written Selkie code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectRules : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_documentation, _ordering, _logging, _configuration, _literal, _typeCount, _presentation, _desktop];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            options.TryGetValue("build_property.IsTestProject", out var test);
            var tests = bool.TryParse(test, out var value) && value;
            if (!tests && start.Compilation.AssemblyName == "Selkie.Presentation")
                start.RegisterOperationAction(Presentation, OperationKind.Invocation, OperationKind.ObjectCreation,
                    OperationKind.PropertyReference);
            if (!tests && (start.Compilation.AssemblyName == "Selkie.Presentation" ||
                start.Compilation.AssemblyName?.StartsWith("Selkie.App", StringComparison.Ordinal) == true))
                start.RegisterOperationAction(Desktop, OperationKind.Invocation, OperationKind.ObjectCreation,
                    OperationKind.PropertyReference);
            start.RegisterSyntaxNodeAction(c => Member(c, tests),
                SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration,
                SyntaxKind.RecordStructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration,
                SyntaxKind.DelegateDeclaration, SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
                SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration);
            start.RegisterSyntaxNodeAction(c => Dependencies(c, tests),
                SyntaxKind.IdentifierName, SyntaxKind.GenericName);
            start.RegisterSyntaxNodeAction(LoggerParameter, SyntaxKind.Parameter);
            if (!tests)
                start.RegisterSyntaxNodeAction(Number, SyntaxKind.NumericLiteralExpression);
        });
    }

    private static void Member(SyntaxNodeAnalysisContext context, bool tests)
    {
        var node = (MemberDeclarationSyntax)context.Node;
        if (node is BaseMethodDeclarationSyntax && node.Parent is TypeDeclarationSyntax owner &&
            owner.Members.TakeWhile(m => m != node).Any(m => m is FieldDeclarationSyntax))
            Report(context, _ordering, "Place methods and constructors before fields and constants.");

        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
        {
            var firstType = node.SyntaxTree.GetRoot().DescendantNodes()
                .First(n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
            if (node != firstType)
                Report(context, _typeCount, "Move this declaration to a separate file.");
        }
        if (tests) return;
        var docs = node.GetLeadingTrivia().Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>().LastOrDefault();
        var symbol = context.SemanticModel.GetDeclaredSymbol(node);
        if (node is BaseMethodDeclarationSyntax && symbol?.DeclaredAccessibility != Accessibility.Public &&
            docs is null) return;
        if (docs is null)
        {
            Report(context, _documentation, "Add XML documentation.");
            return;
        }

        var tree = node.SyntaxTree;
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(tree);
        options.TryGetValue("max_line_length", out var configured);
        var limit = int.TryParse(configured, out var length) ? length : DEFAULT_WIDTH;
        var lines = tree.GetText().Lines;
        var declaration = lines.GetLineFromPosition(node.SpanStart);
        var indent = declaration.ToString().Substring(0, node.SpanStart - declaration.Start);
        var first = lines.GetLineFromPosition(docs.SpanStart).LineNumber;
        var content = new List<string>();
        foreach (var line in lines.Skip(first).Take(declaration.LineNumber - first))
        {
            var text = line.ToString();
            if (!text.StartsWith(indent + PREFIX, StringComparison.Ordinal) || text.Length > limit)
            {
                Report(context, _documentation, $"Align /// with the declaration and stay within {limit} columns.");
                return;
            }
            content.Add(text.Substring(indent.Length + PREFIX.Length).Trim());
        }
        foreach (var tag in docs.DescendantNodes().OfType<XmlElementSyntax>())
        {
            var span = tag.GetLocation().GetLineSpan();
            string Markup(int index) => lines[index].ToString().Trim().Substring(PREFIX.Length).Trim();
            if (span.StartLinePosition.Line == span.EndLinePosition.Line ||
                (Markup(span.StartLinePosition.Line) != tag.StartTag.ToString()
                || Markup(span.EndLinePosition.Line) != tag.EndTag.ToString()))
                Report(context, _documentation, "Put paired XML tags on separate lines.");
        }
        XElement xml;
        try { xml = XElement.Parse("<doc>" + string.Join("\n", content) + "</doc>"); }
        catch (System.Xml.XmlException)
        {
            Report(context, _documentation, "Invalid XML documentation.");
            return;
        }
        if (xml.Element("inheritdoc") != null && symbol is INamedTypeSymbol inherited &&
            (inherited.Interfaces.Length > 0 || inherited.BaseType?.SpecialType == SpecialType.None)) return;
        if (xml.Element("inheritdoc") != null && symbol is IMethodSymbol method &&
            (method.IsOverride || method.ExplicitInterfaceImplementations.Length > 0 ||
             method.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers(method.Name))
                .Any(m => method.Equals(method.ContainingType.FindImplementationForInterfaceMember(m),
                    SymbolEqualityComparer.Default)))) return;
        if (string.IsNullOrWhiteSpace(xml.Element("summary")?.Value))
            Report(context, _documentation, "Provide a meaningful summary or inherit the contract.");
        var names = node.ChildNodes().OfType<ParameterListSyntax>()
            .SelectMany(p => p.Parameters).Select(p => p.Identifier.ValueText).ToList();
        foreach (var param in xml.Elements("param"))
            if (!names.Remove((string?)param.Attribute("name") ?? "") || string.IsNullOrWhiteSpace(param.Value))
                Report(context, _documentation, "Use a unique parameter name and nonempty description.");
        if (names.Count > 0)
            Report(context, _documentation, "Document parameters " + string.Join(", ", names));
    }

    private static void Desktop(OperationAnalysisContext context)
    {
        var owner = context.ContainingSymbol.ContainingType;
        var scope = owner?.ContainingNamespace.ToDisplayString() ?? "";
        if (!scope.StartsWith("Selkie.App.Views", StringComparison.Ordinal)
            && !scope.StartsWith("Selkie.Presentation", StringComparison.Ordinal)
            && owner?.ToDisplayString() != "Selkie.App.MainWindow") return;
        var violation = context.Operation switch
        {
            IObjectCreationOperation creation => creation.Type?.ToDisplayString() is
                "Selkie.App.Hosting.LocalRun" or "Selkie.App.Hosting.WindowsCredentials" or
                "Selkie.Persistence.SqliteStore" or "Selkie.Persistence.GitWorkspace",
            IInvocationOperation invocation => invocation.TargetMethod.Name switch
            {
                "GetResult" => invocation.TargetMethod.ContainingType.ContainingNamespace.ToDisplayString()
                    == "System.Runtime.CompilerServices",
                "Wait" or "WaitAll" or "WaitAny" => IsTask(invocation.TargetMethod.ContainingType),
                _ => false
            },
            IPropertyReferenceOperation property => property.Property.Name == "Result"
                && IsTask(property.Property.ContainingType),
            _ => false
        };
        if (violation)
            context.ReportDiagnostic(Diagnostic.Create(_desktop, context.Operation.Syntax.GetLocation(),
                "Inject desktop services and await asynchronous operations in the UI."));

        static bool IsTask(INamedTypeSymbol type) => type.Name is "Task" or "ValueTask"
            && type.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks";
    }

    private static void Presentation(OperationAnalysisContext context)
    {
        var owner = context.Operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod.ContainingType,
            IObjectCreationOperation creation => creation.Constructor?.ContainingType,
            IPropertyReferenceOperation property => property.Property.ContainingType,
            _ => null
        };
        var pathBasedStream = context.Operation is IObjectCreationOperation { Constructor: { } constructor }
            && constructor.ContainingType.ToDisplayString() is "System.IO.StreamReader" or "System.IO.StreamWriter"
            && constructor.Parameters.Length > 0
            && constructor.Parameters[0].Type.SpecialType == SpecialType.System_String;
        if (pathBasedStream || owner?.ToDisplayString() is "System.IO.File" or "System.IO.Directory"
            or "System.IO.FileStream"
            or "System.IO.FileInfo" or "System.IO.DirectoryInfo" or "System.IO.FileSystemInfo"
            or "System.Net.Http.HttpClient" or "System.Net.Sockets.TcpClient" or "System.Diagnostics.Process")
            context.ReportDiagnostic(Diagnostic.Create(_presentation, context.Operation.Syntax.GetLocation(),
                "Use an injected adapter for files, network connections and processes."));
    }

    private static bool IsLogger(ITypeSymbol type) => type.Name == "ILogger" &&
        type.ContainingNamespace.ToDisplayString() == "Microsoft.Extensions.Logging";

    private static bool ForwardsLogger(SyntaxNodeAnalysisContext context, ConstructorInitializerSyntax initializer,
        IParameterSymbol logger)
    {
        foreach (var argument in initializer.ArgumentList.Arguments)
        {
            if (context.SemanticModel.GetOperation(argument) is not IArgumentOperation { Parameter: { } target } ||
                !IsLogger(target.Type) || !target.ContainingSymbol.Locations.Any(location => location.IsInSource))
                continue;
            if (SymbolEqualityComparer.Default.Equals(logger,
                context.SemanticModel.GetSymbolInfo(argument.Expression).Symbol)) return true;
        }
        return false;
    }

    private static void LoggerParameter(SyntaxNodeAnalysisContext context)
    {
        var p = (ParameterSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(p) is not IParameterSymbol parameter ||
            !IsLogger(parameter.Type)) return;
        if (parameter.NullableAnnotation == NullableAnnotation.Annotated || parameter.IsOptional)
            Report(context, _logging, "Require a non-nullable logger.");
        if (p.Parent?.Parent is TypeDeclarationSyntax)
            Report(context, _logging, "Use an explicit constructor to guard the logger before initialization.");
        if (p.Parent?.Parent is ConstructorDeclarationSyntax { Initializer: { } initializer } &&
            ForwardsLogger(context, initializer, parameter)) return;
        if (p.Parent?.Parent is not BaseMethodDeclarationSyntax method || method.SemicolonToken != default &&
            method.ExpressionBody is null) return;
        if (method.Body != null)
            foreach (var statement in method.Body.Statements)
            {
                if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } ||
                    context.SemanticModel.GetSymbolInfo(call).Symbol is not IMethodSymbol
                        { Name: "ThrowIfNull", ContainingType: { } guard } ||
                    guard.ToDisplayString() != "System.ArgumentNullException") break;
                var argument = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
                if (argument != null && parameter.Equals(context.SemanticModel.GetSymbolInfo(argument).Symbol,
                    SymbolEqualityComparer.Default)) return;
            }
        Report(context, _logging, "Check the logger with ArgumentNullException.ThrowIfNull before use.");
    }

    private static void Dependencies(SyntaxNodeAnalysisContext context, bool tests)
    {
        var name = ((SimpleNameSyntax)context.Node).Identifier.ValueText;
        if (name is "NullLogger" or "NullLoggerFactory")
            Report(context, _logging, "Use a configured logger or an explicit test logger.");
        if (tests || name is not ("GetEnvironmentVariable" or "GetEnvironmentVariables" or
            "IConfiguration" or "IConfigurationSection" or "IConfigurationRoot" or
            "IConfigurationBuilder" or "GetConnectionString" or "GetChildren" or "AsEnumerable" or
            "ConfigurationManager" or "ConfigurationBuilder" or "ConfigurationBinder" or "GetSection" or
            "GetRequiredSection" or "GetValue" or "Bind" or "Get" or "Configuration")) return;
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node).Symbol;
        var ns = symbol?.ContainingNamespace?.ToDisplayString();
        if (ns != "Microsoft.Extensions.Configuration" &&
            symbol?.ContainingType?.ToDisplayString() != "System.Environment" &&
            symbol is not IPropertySymbol { Type.Name: "IConfiguration" }) return;
        if (!IsComposition(context))
            Report(context, _configuration, "Read configuration only in the host or DI registration.");
    }

    private static bool IsComposition(SyntaxNodeAnalysisContext context)
    {
        var owner = context.ContainingSymbol;
        var composition = context.Compilation.GetTypeByMetadataName("Selkie.App.Hosting.Composition");
        var global = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (composition != null && SymbolEqualityComparer.Default.Equals(owner?.ContainingType, composition) &&
            global.TryGetValue("build_property.RootNamespace", out var root) && root == "Selkie.App")
            return true;
        var services = context.Compilation.GetTypeByMetadataName(
            "Microsoft.Extensions.DependencyInjection.IServiceCollection");
        if (services == null) return false;
        for (var member = owner; member is IMethodSymbol method; member = method.ContainingSymbol)
            if (method.IsStatic && method.Parameters.Any(parameter =>
                SymbolEqualityComparer.Default.Equals(parameter.Type, services))) return true;
        return false;
    }

    private static void Number(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.ToString() is "0" or "1" || context.Node.Ancestors().Any(n =>
            n is AttributeSyntax or EnumMemberDeclarationSyntax or ParameterSyntax or LocalDeclarationStatementSyntax
                or PropertyDeclarationSyntax { Initializer: not null } ||
            n is FieldDeclarationSyntax field &&
            (field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)))) return;
        Report(context, _literal, "Give the numeric value a descriptive name.");
    }

    private static void Report(SyntaxNodeAnalysisContext c, DiagnosticDescriptor rule, string message) =>
        c.ReportDiagnostic(Diagnostic.Create(rule, c.Node.GetLocation(), message));

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "Selkie", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor _desktop = Rule("SEL008", "Desktop service boundaries");
    private static readonly DiagnosticDescriptor _presentation = Rule("SEL007", "Presentation I/O boundary");
    private static readonly DiagnosticDescriptor _typeCount = Rule("SEL006", "One type per file");
    private const int DEFAULT_WIDTH = 120;
    private const string PREFIX = "///";
    private static readonly DiagnosticDescriptor _documentation = Rule("SEL001", "XML documentation");
    private static readonly DiagnosticDescriptor _ordering = Rule("SEL002", "Field order");
    private static readonly DiagnosticDescriptor _logging = Rule("SEL003", "Logger dependency");
    private static readonly DiagnosticDescriptor _configuration = Rule("SEL004", "Configuration boundary");
    private static readonly DiagnosticDescriptor _literal = Rule("SEL005", "Numeric literal");
}
