using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Transpose.Compiler;

namespace Transpose.Translator.Tests;

/// <summary>
/// Roslyn source generators run by <c>tps</c> (<see cref="SourceGenerators"/>), and the analyzer
/// assemblies <see cref="ProjectResolver"/> picks for a project.
///
/// <para>
/// An IDE runs every generator a project's packages ship and analyses the code they write; <c>tps</c>
/// used to run none, so generated members existed for the editor and were missing for the compiler.
/// The generators here are compiled in the test process from source, written to a temporary DLL and
/// handed to the translator exactly as a package's <c>analyzers</c> folder would be.
/// </para>
/// </summary>
[TestClass]
public sealed class SourceGeneratorTests
{
    private string _root = "";
    private string? _previousCacheEnv;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "tps-gen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _previousCacheEnv = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        Environment.SetEnvironmentVariable("NUGET_PACKAGES", Path.Combine(_root, "packages"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        Environment.SetEnvironmentVariable("NUGET_PACKAGES", _previousCacheEnv);
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>Adds a <c>Greet()</c> method to every partial class marked <c>[Greet]</c>, and a
    /// <c>GeneratedInfo</c> class that reports a global option.</summary>
    private const string GreetGenerator = """
        using System.Linq;
        using System.Text;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.CSharp.Syntax;

        [Generator]
        public sealed class GreetGenerator : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context)
            {
                context.RegisterPostInitializationOutput(c => c.AddSource("GreetAttribute.g.cs",
                    "[System.AttributeUsage(System.AttributeTargets.Class)] public sealed class GreetAttribute : System.Attribute { }"));

                var classes = context.SyntaxProvider.ForAttributeWithMetadataName("GreetAttribute",
                    (node, _) => node is ClassDeclarationSyntax,
                    (ctx, _) => ctx.TargetSymbol.Name);
                context.RegisterSourceOutput(classes, (c, name) => c.AddSource(name + ".Greet.g.cs",
                    "public partial class " + name + " { public string Greet() => \"Hello from " + name + "\"; }"));

                var tool = context.AnalyzerConfigOptionsProvider.Select((o, _) =>
                    o.GlobalOptions.TryGetValue("build_property.TransposeCompiler", out var v) ? v : "none");
                context.RegisterSourceOutput(tool, (c, v) => c.AddSource("GeneratedInfo.g.cs",
                    "public static class GeneratedInfo { public const string Tool = \"" + v + "\"; }"));
            }
        }
        """;

    private const string ThrowingGenerator = """
        using Microsoft.CodeAnalysis;

        [Generator]
        public sealed class ThrowingGenerator : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context)
                => context.RegisterSourceOutput(context.CompilationProvider, (c, _) => throw new System.InvalidOperationException("boom"));
        }
        """;

    /// <summary>Compiles a generator into <c>_root/&lt;name&gt;.dll</c> against the Roslyn this process runs.</summary>
    private string CompileGenerator(string name, string source)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Where(a => a.GetName().Name is { } n && (n == "netstandard" || n == "System.Runtime" || n == "System.Collections"
                        || n == "System.Linq" || n == "System.Collections.Immutable" || n == "System.Private.CoreLib"
                        || n == "Microsoft.CodeAnalysis" || n == "Microsoft.CodeAnalysis.CSharp"))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .ToList();
        var compilation = CSharpCompilation.Create(name,
            new[] { CSharpSyntaxTree.ParseText(source) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var path = Path.Combine(_root, name + ".dll");
        var emit = compilation.Emit(path);
        Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
        return path;
    }

    private static async Task<string> TranslateAndRun(string source, IReadOnlyList<string> analyzers, IReadOnlyDictionary<string, string>? options = null)
    {
        var result = new RoslynTranslator().BuildAssembly(
            new[] { ("App.cs", source) }, CompilationBuilder.DefaultAssemblyName, extraReferencePaths: null,
            emitAssembly: false, analyzerPaths: analyzers, generatorOptions: options);
        Assert.IsTrue(result.Success, string.Join("\n", result.Errors.Select(d => d.ToString())));
        return (await NodeJsRunner.RunAsync(RoslynTranslator.LoadRuntime() + "\n" + result.Javascript)).Replace("\r\n", "\n").Trim();
    }

    [TestMethod]
    public async Task GeneratedMembersAreTranslatedAndRun()
    {
        var generator = CompileGenerator("GreetGen", GreetGenerator);
        var output = await TranslateAndRun("""
            using System;

            [Greet]
            public partial class Robot { }

            public class Program
            {
                public static void Main()
                {
                    Console.WriteLine(new Robot().Greet());
                    Console.WriteLine(GeneratedInfo.Tool);
                }
            }
            """, new[] { generator }, new Dictionary<string, string> { ["build_property.TransposeCompiler"] = "tps" });

        Assert.AreEqual("Hello from Robot\ntps", output);
    }

    [TestMethod]
    public void WithoutTheGeneratorTheGeneratedMembersAreMissing()
    {
        var result = new RoslynTranslator().BuildAssembly(
            new[] { ("App.cs", "[Greet] public partial class Robot { } public class Program { public static void Main() { new Robot().Greet(); } }") },
            CompilationBuilder.DefaultAssemblyName, extraReferencePaths: null, emitAssembly: false);
        Assert.IsFalse(result.Success);
    }

    [TestMethod]
    public void AGeneratorThatThrowsFailsTheBuildAndSaysWhich()
    {
        var generator = CompileGenerator("ThrowGen", ThrowingGenerator);
        var result = new RoslynTranslator().BuildAssembly(
            new[] { ("App.cs", "public class Program { public static void Main() { } }") },
            CompilationBuilder.DefaultAssemblyName, extraReferencePaths: null,
            emitAssembly: false, analyzerPaths: new[] { generator });

        Assert.IsFalse(result.Success);
        var error = result.Errors.Single(d => d.Id == "TPS0011");
        StringAssert.Contains(error.GetMessage(), "ThrowingGenerator");
        StringAssert.Contains(error.GetMessage(), "boom");
    }

    [TestMethod]
    public void AnAssemblyThatIsNotAnAnalyzerIsAWarningNotAnError()
    {
        var notAnAssembly = Path.Combine(_root, "Broken.dll");
        File.WriteAllBytes(notAnAssembly, new byte[] { 1, 2, 3 });
        var result = new RoslynTranslator().BuildAssembly(
            new[] { ("App.cs", "public class Program { public static void Main() { } }") },
            CompilationBuilder.DefaultAssemblyName, extraReferencePaths: null,
            emitAssembly: false, analyzerPaths: new[] { notAnAssembly });

        Assert.IsTrue(result.Success, string.Join("\n", result.Errors));
        Assert.IsTrue(result.Diagnostics.Any(d => d.Id == "TPS0109" && d.Severity == DiagnosticSeverity.Warning));
    }

    [TestMethod]
    public async Task ARebuiltGeneratorIsLoadedAgain()
    {
        var path = Path.Combine(_root, "Versioned.dll");
        File.Copy(CompileGenerator("V1", GreetGenerator.Replace("Hello from", "One from")), path);
        Assert.AreEqual("One from Robot", await TranslateAndRun(
            "[Greet] public partial class Robot { } public class Program { public static void Main() { System.Console.WriteLine(new Robot().Greet()); } }",
            new[] { path }));

        File.Copy(CompileGenerator("V2", GreetGenerator.Replace("Hello from", "Two from")), path, overwrite: true);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.AreEqual("Two from Robot", await TranslateAndRun(
            "[Greet] public partial class Robot { } public class Program { public static void Main() { System.Console.WriteLine(new Robot().Greet()); } }",
            new[] { path }));
    }

    // ---- which analyzers a project gets ----

    private string Write(string rel, string content)
    {
        var full = Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private void Touch(string rel) => Write(rel, "");

    private void Package(string id, string version, params string[] files)
    {
        var dir = $"packages/{id.ToLowerInvariant()}/{version}";
        Write($"{dir}/{id.ToLowerInvariant()}.nuspec",
            $"<package><metadata><id>{id}</id><version>{version}</version></metadata></package>");
        foreach (var f in files) Touch($"{dir}/{f}");
    }

    private static List<string> Names(IEnumerable<string> paths)
        => paths.Select(p => Path.GetRelativePath(Path.GetDirectoryName(Path.GetDirectoryName(p)!)!, p).Replace('\\', '/')).ToList();

    [TestMethod]
    public void APackagesCSharpAnalyzersAreCollected()
    {
        Package("Gen", "1.0.0", "analyzers/dotnet/cs/Gen.dll", "analyzers/dotnet/Neutral.dll", "analyzers/dotnet/vb/Gen.Vb.dll", "lib/netstandard2.0/Gen.Runtime.dll");
        var csproj = Write("app/app.csproj", """
            <Project><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Gen" Version="1.0.0" /></ItemGroup></Project>
            """);

        var project = ProjectResolver.Resolve(csproj);

        CollectionAssert.AreEquivalent(new[] { "Neutral.dll", "Gen.dll" }, project.AnalyzerPaths.Select(Path.GetFileName).ToList());
        Assert.IsFalse(project.ReferencePaths.Any(p => p.Contains("analyzers")), "an analyzer is not a compile reference");
    }

    [TestMethod]
    public void TheHighestRoslynFolderThisCompilerSatisfiesIsChosen()
    {
        Package("Gen", "1.0.0", "analyzers/dotnet/roslyn3.11/cs/Old.dll", "analyzers/dotnet/roslyn4.0/cs/Mid.dll", "analyzers/dotnet/roslyn99.0/cs/Future.dll");
        var picked = ProjectResolver.PackageAnalyzers(Path.Combine(_root, "packages", "gen", "1.0.0")).Select(Path.GetFileName).ToList();
        CollectionAssert.AreEqual(new[] { "Mid.dll" }, picked);
    }

    [TestMethod]
    public void ExcludeAssetsAnalyzersLeavesThemOut()
    {
        Package("Gen", "1.0.0", "analyzers/dotnet/cs/Gen.dll");
        Package("Other", "1.0.0", "analyzers/dotnet/cs/Other.dll");
        var csproj = Write("app/app.csproj", """
            <Project><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Gen" Version="1.0.0" ExcludeAssets="analyzers" />
                <PackageReference Include="Other" Version="1.0.0" IncludeAssets="compile;analyzers" />
              </ItemGroup></Project>
            """);

        CollectionAssert.AreEqual(new[] { "Other.dll" }, ProjectResolver.Resolve(csproj).AnalyzerPaths.Select(Path.GetFileName).ToList());
    }

    [TestMethod]
    public void ATransitivePackagesAnalyzersFlowAndTheWinningVersionsAreUsed()
    {
        Package("Gen", "1.0.0", "analyzers/dotnet/cs/Gen.dll");
        Package("Gen", "2.0.0", "analyzers/dotnet/cs/Gen.dll");
        Write("packages/lib/1.0.0/lib.nuspec", """
            <package><metadata><id>Lib</id><version>1.0.0</version><dependencies><dependency id="Gen" version="1.0.0" /></dependencies></metadata></package>
            """);
        var csproj = Write("app/app.csproj", """
            <Project><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Lib" Version="1.0.0" />
                <PackageReference Include="Gen" Version="2.0.0" />
              </ItemGroup></Project>
            """);

        var analyzers = ProjectResolver.Resolve(csproj).AnalyzerPaths;
        Assert.AreEqual(1, analyzers.Count);
        StringAssert.Contains(analyzers[0].Replace('\\', '/'), "/gen/2.0.0/");
    }

    [TestMethod]
    public void AnAnalyzerItemAndAnAnalyzerProjectReferenceAreCollectedAndTheProjectIsNotCompiled()
    {
        Touch("tools/Explicit.dll");
        Write("gen/Gen.csproj", """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup></Project>
            """);
        Write("gen/GenSource.cs", "this is not Transpose code");
        Touch("gen/bin/Debug/netstandard2.0/Gen.dll");
        var csproj = Write("app/app.csproj", """
            <Project><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <Analyzer Include="../tools/Explicit.dll" />
                <ProjectReference Include="../gen/Gen.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup></Project>
            """);
        Write("app/Program.cs", "public class Program { }");

        var project = ProjectResolver.Resolve(csproj);

        CollectionAssert.AreEquivalent(new[] { "Explicit.dll", "Gen.dll" }, project.AnalyzerPaths.Select(Path.GetFileName).ToList());
        Assert.IsFalse(project.Sources.Any(s => s.path.Contains("GenSource")), "a generator project's sources are not compiled");
        Assert.IsFalse(project.ReferencePaths.Any(p => p.EndsWith("Gen.dll")), "nor is it referenced");
        CollectionAssert.AreEqual(Array.Empty<string>(), ProjectResolver.ReferencedProjectsInBuildOrder(csproj).ToList(),
            "nor built by tps as a dependency");
    }
}
