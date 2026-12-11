using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotnetAutomaticInterface;

[Generator]
public class AutomaticInterfaceGenerator : IIncrementalGenerator
{
    public const string DefaultAttributeName = "GenerateAutomaticInterface";
    public const string IgnoreAutomaticInterfaceAttributeName = "IgnoreAutomaticInterface";
    public const string NamespaceParameterName = "namespaceName";
    public const string InterfaceParameterName = "interfaceName";
    public const string AsInternalParameterName = "asInternal";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterDefaultAttribute();
        context.RegisterIgnoreAttribute();

        var classes = context
            .SyntaxProvider.ForAttributeWithMetadataName(
                $"DotnetAutomaticInterface.{DefaultAttributeName}Attribute",
                (node, _) => node is ClassDeclarationSyntax,
                (ctx, _) => (ITypeSymbol)ctx.TargetSymbol
            )
            .Collect();

        context.RegisterSourceOutput(classes, GenerateCode);
    }

    private static void GenerateCode(
        SourceProductionContext context,
        ImmutableArray<ITypeSymbol> enumerations
    )
    {
        if (enumerations.IsDefaultOrEmpty)
        {
            return;
        }

        var generatedInterfaceNames = enumerations
            .Select(TryGetInterfaceNameFor)
            .Where(name => name != null)
            .Cast<string>()
            .ToList();

        foreach (var type in enumerations)
        {
            var typeNamespace = type.ContainingNamespace.IsGlobalNamespace
                ? $"${Guid.NewGuid()}"
                : $"{type.ContainingNamespace}";

            string code;
            try
            {
                code = Builder.BuildInterfaceFor(type, generatedInterfaceNames);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // An exception escaping a generator drops all of its output (CS8785), i.e. every
                // interface of the project. Report this class and keep generating the others.
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        GenerationFailed,
                        type.Locations.FirstOrDefault(),
                        type.Name,
                        $"{ex.GetType().Name}: {ex.Message}"
                    )
                );
                continue;
            }

            var hintName = $"{typeNamespace}.I{type.Name}";
            context.AddSource(hintName, code);
        }
    }

    // Only used to resolve references between generated interfaces; a class that fails here is
    // reported by BuildInterfaceFor below, so it must not stop the others.
    private static string? TryGetInterfaceNameFor(ITypeSymbol type)
    {
        try
        {
            return Builder.GetInterfaceNameFor(type);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private static readonly DiagnosticDescriptor GenerationFailed = new(
        id: "DAI001",
        title: "Interface could not be generated",
        messageFormat: "DotnetAutomaticInterface could not generate the interface for '{0}': {1}",
        category: "DotnetAutomaticInterface",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );
}
