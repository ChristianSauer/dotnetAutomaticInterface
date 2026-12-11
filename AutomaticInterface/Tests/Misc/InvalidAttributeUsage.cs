using DotnetAutomaticInterface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Tests.Misc;

/// <summary>
/// Half-typed or wrong attribute usages, as the IDE (e.g. Hot Reload) compiles them while
/// someone is editing. The attribute then binds with errors and Roslyn can hand out an
/// AttributeConstructor without matching ConstructorArguments. The generator must not throw
/// (CS8785 drops all generated interfaces of the project, not only the broken one).
/// </summary>
public class InvalidAttributeUsage
{
    [Theory]
    [InlineData("[GenerateAutomaticInterface(42)]")]
    [InlineData("[GenerateAutomaticInterface(\"Ns\", \"IName\", true, \"extra\")]")]
    [InlineData("[GenerateAutomaticInterface(interfaceName: 42)]")]
    [InlineData("[GenerateAutomaticInterface(asInternal: \"yes\")]")]
    [InlineData("[GenerateAutomaticInterface(unknown: \"x\")]")]
    [InlineData("[GenerateAutomaticInterface(\"Ns\",)]")]
    [InlineData("[GenerateAutomaticInterface(Missing.Constant)]")]
    public void DoesNotThrowOnInvalidAttribute(string attribute)
    {
        var code = $$"""
            using DotnetAutomaticInterface;

            namespace AutomaticInterfaceExample;

            {{attribute}}
            public class BrokenClass
            {
                public void Broken() { }
            }

            [GenerateAutomaticInterface]
            public class FineClass
            {
                public void Fine() { }
            }
            """;

        var compilation = CSharpCompilation.Create(
            "SourceGeneratorTests",
            [CSharpSyntaxTree.ParseText(code)],
            AppDomain
                .CurrentDomain.GetAssemblies()
                .Where(assembly => !assembly.IsDynamic)
                .Select(assembly => MetadataReference.CreateFromFile(assembly.Location)),
            new(OutputKind.DynamicallyLinkedLibrary)
        );

        var result = CSharpGeneratorDriver
            .Create(new AutomaticInterfaceGenerator())
            .RunGenerators(compilation)
            .GetRunResult();

        Assert.All(result.Results, r => Assert.Null(r.Exception));
        Assert.Contains(
            result.GeneratedTrees,
            tree => tree.ToString().Contains("public partial interface IFineClass")
        );
    }
}
