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
        [Documentation, Ordering, Logging, Configuration, Literal, TypeCount];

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
            Report(context, Ordering, "Place methods and constructors before fields and constants.");

        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
        {
            var firstType = node.SyntaxTree.GetRoot().DescendantNodes()
                .First(n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
            if (node != firstType)
                Report(context, TypeCount, "Move this declaration to a separate file.");
        }
        if (tests) return;
        var docs = node.GetLeadingTrivia().Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>().LastOrDefault();
        var symbol = context.SemanticModel.GetDeclaredSymbol(node);
        if (node is BaseMethodDeclarationSyntax && symbol?.DeclaredAccessibility != Accessibility.Public &&
            docs is null) return;
        if (docs is null)
        {
            Report(context, Documentation, "Add XML documentation.");
            return;
        }

        var tree = node.SyntaxTree;
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(tree);
        options.TryGetValue("max_line_length", out var configured);
        var limit = int.TryParse(configured, out var length) ? length : DefaultWidth;
        var lines = tree.GetText().Lines;
        var declaration = lines.GetLineFromPosition(node.SpanStart);
        var indent = declaration.ToString().Substring(0, node.SpanStart - declaration.Start);
        var first = lines.GetLineFromPosition(docs.SpanStart).LineNumber;
        var content = new List<string>();
        foreach (var line in lines.Skip(first).Take(declaration.LineNumber - first))
        {
            var text = line.ToString();
            if (!text.StartsWith(indent + Prefix, StringComparison.Ordinal) || text.Length > limit)
            {
                Report(context, Documentation, $"Align /// with the declaration and stay within {limit} columns.");
                return;
            }
            content.Add(text.Substring(indent.Length + Prefix.Length).Trim());
        }
        foreach (var tag in docs.DescendantNodes().OfType<XmlElementSyntax>())
        {
            var span = tag.GetLocation().GetLineSpan();
            if (span.StartLinePosition.Line == span.EndLinePosition.Line ||
                (lines[span.StartLinePosition.Line].ToString().Trim().Substring(Prefix.Length).Trim() != tag.StartTag.ToString()
                || lines[span.EndLinePosition.Line].ToString().Trim().Substring(Prefix.Length).Trim() != tag.EndTag.ToString()))
                Report(context, Documentation, "Put paired XML tags on separate lines.");
        }
        XElement xml;
        try { xml = XElement.Parse("<doc>" + string.Join("\n", content) + "</doc>"); }
        catch (System.Xml.XmlException)
        {
            Report(context, Documentation, "Invalid XML documentation.");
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
            Report(context, Documentation, "Provide a meaningful summary or inherit the contract.");
        var names = node.ChildNodes().OfType<ParameterListSyntax>()
            .SelectMany(p => p.Parameters).Select(p => p.Identifier.ValueText).ToList();
        foreach (var param in xml.Elements("param"))
            if (!names.Remove((string?)param.Attribute("name") ?? "") || string.IsNullOrWhiteSpace(param.Value))
                Report(context, Documentation, "Use a unique parameter name and nonempty description.");
        if (names.Count > 0)
            Report(context, Documentation, "Document parameters " + string.Join(", ", names));
    }

    private static void LoggerParameter(SyntaxNodeAnalysisContext context)
    {
        var p = (ParameterSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(p) is not IParameterSymbol parameter ||
            parameter.Type.Name != "ILogger" ||
            parameter.Type.ContainingNamespace.ToDisplayString() != "Microsoft.Extensions.Logging") return;
        if (parameter.NullableAnnotation == NullableAnnotation.Annotated || parameter.IsOptional)
            Report(context, Logging, "Require a non-nullable logger.");
        if (p.Parent?.Parent is TypeDeclarationSyntax)
            Report(context, Logging, "Use an explicit constructor to guard the logger before initialization.");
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
        Report(context, Logging, "Check the logger with ArgumentNullException.ThrowIfNull before use.");
    }

    private static void Dependencies(SyntaxNodeAnalysisContext context, bool tests)
    {
        var name = ((SimpleNameSyntax)context.Node).Identifier.ValueText;
        if (name is "NullLogger" or "NullLoggerFactory")
            Report(context, Logging, "Use a configured logger or an explicit test logger.");
        if (tests || name is not ("IConfiguration" or "IConfigurationSection" or "IConfigurationRoot" or
            "IConfigurationBuilder" or "GetConnectionString" or "GetChildren" or "AsEnumerable" or
            "ConfigurationManager" or "ConfigurationBuilder" or "ConfigurationBinder" or "GetSection" or
            "GetRequiredSection" or "GetValue" or "Bind" or "Get" or "Configuration")) return;
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node).Symbol;
        var ns = symbol?.ContainingNamespace?.ToDisplayString();
        if (ns != "Microsoft.Extensions.Configuration" &&
            symbol is not IPropertySymbol { Type.Name: "IConfiguration" }) return;
        var type = context.ContainingSymbol?.ContainingType;
        if (type?.ToDisplayString() != "Selkie.App.App" && type?.Name != "ServiceCollectionExtensions")
            Report(context, Configuration, "Read configuration only in the host or DI registration.");
    }

    private static void Number(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.ToString() is "0" or "1" || context.Node.Ancestors().Any(n =>
            n is AttributeSyntax or EnumMemberDeclarationSyntax or ParameterSyntax or LocalDeclarationStatementSyntax
                or PropertyDeclarationSyntax { Initializer: not null } ||
            n is FieldDeclarationSyntax field &&
            (field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)))) return;
        Report(context, Literal, "Give the numeric value a descriptive name.");
    }

    private static void Report(SyntaxNodeAnalysisContext c, DiagnosticDescriptor rule, string message) =>
        c.ReportDiagnostic(Diagnostic.Create(rule, c.Node.GetLocation(), message));

    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "Selkie", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor TypeCount = Rule("SEL006", "One type per file");
    private const int DefaultWidth = 120;
    private const string Prefix = "///";
    private static readonly DiagnosticDescriptor Documentation = Rule("SEL001", "XML documentation");
    private static readonly DiagnosticDescriptor Ordering = Rule("SEL002", "Field order");
    private static readonly DiagnosticDescriptor Logging = Rule("SEL003", "Logger dependency");
    private static readonly DiagnosticDescriptor Configuration = Rule("SEL004", "Configuration boundary");
    private static readonly DiagnosticDescriptor Literal = Rule("SEL005", "Numeric literal");
}
