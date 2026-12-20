using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Selkie.Analyzers;

/// <summary>
/// Enforces source conventions across hand-written Selkie code.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectRules : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_documentation, _ordering, _logging, _configuration, _literal, _typeCount];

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

    private static void LoggerParameter(SyntaxNodeAnalysisContext context)
    {
        var p = (ParameterSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(p) is not IParameterSymbol parameter ||
            parameter.Type.Name != "ILogger" ||
            parameter.Type.ContainingNamespace.ToDisplayString() != "Microsoft.Extensions.Logging") return;
        if (parameter.NullableAnnotation == NullableAnnotation.Annotated || parameter.IsOptional)
            Report(context, _logging, "Require a non-nullable logger.");
        if (p.Parent?.Parent is TypeDeclarationSyntax)
            Report(context, _logging, "Use an explicit constructor to guard the logger before initialization.");
        if (p.Parent?.Parent is ConstructorDeclarationSyntax { Initializer: { } initializer } &&
            initializer.ArgumentList.Arguments.Any(a => a.Expression.ToString() == parameter.Name)) return;
        if (p.Parent?.Parent is not BaseMethodDeclarationSyntax method || method.SemicolonToken != default &&
            method.ExpressionBody is null) return;
        if (method.Body != null)
            foreach (var statement in method.Body.Statements)
            {
                if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } ||
                    context.SemanticModel.GetSymbolInfo(call).Symbol is not IMethodSymbol
                        { Name: "ThrowIfNull", ContainingType.Name: "ArgumentNullException" }) break;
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
        var type = context.ContainingSymbol?.ContainingType;
        if (type?.ToDisplayString() != "Selkie.App.Hosting.Composition" && type?.Name != "ServiceCollectionExtensions")
            Report(context, _configuration, "Read configuration only in the host or DI registration.");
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

    private static readonly DiagnosticDescriptor _typeCount = Rule("SEL006", "One type per file");
    private const int DEFAULT_WIDTH = 120;
    private const string PREFIX = "///";
    private static readonly DiagnosticDescriptor _documentation = Rule("SEL001", "XML documentation");
    private static readonly DiagnosticDescriptor _ordering = Rule("SEL002", "Field order");
    private static readonly DiagnosticDescriptor _logging = Rule("SEL003", "Logger dependency");
    private static readonly DiagnosticDescriptor _configuration = Rule("SEL004", "Configuration boundary");
    private static readonly DiagnosticDescriptor _literal = Rule("SEL005", "Numeric literal");
}
