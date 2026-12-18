using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Transpose.Translator;

/// <summary>
/// Runs the Roslyn source generators a project references, before anything is translated.
///
/// <para>
/// An IDE runs every generator a project's packages ship in their <c>analyzers</c> folder (and every
/// <c>&lt;Analyzer&gt;</c> item), and analyses the code they write. <c>tps</c> used to run none, so a
/// generator-backed property was declared for the editor and missing for the compiler. This closes
/// that gap the way MSBuild does: the generators are run once over the compilation, their output joins
/// it as ordinary syntax trees, and from there on generated code is translated like any other source.
/// Which generators run is decided by the caller (<c>ProjectResolver</c> collects them as MSBuild
/// would); this class only loads and runs them.
/// </para>
///
/// <para>
/// Generators are loaded into one collectible <see cref="AssemblyLoadContext"/> per generator file
/// version, from bytes, so the file is never locked: watch mode rebuilds a generator project while the
/// compiler is running, and a locked DLL would fail that build. The Roslyn and BCL assemblies a
/// generator links against resolve to the compiler's own copies, exactly as in csc. A file is loaded
/// again only when its length or write time changes.
/// </para>
/// </summary>
public static class SourceGenerators
{
    /// <summary>The generators in <paramref name="analyzerPaths"/>, in path order.</summary>
    public static IReadOnlyList<ISourceGenerator> Load(IEnumerable<string> analyzerPaths, List<Diagnostic> diagnostics)
    {
        var generators = new List<ISourceGenerator>();
        foreach (var path in analyzerPaths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Path.GetFullPath).Distinct(StringComparer.Ordinal))
        {
            if (!File.Exists(path)) continue;
            try
            {
                generators.AddRange(LoadFile(path));
            }
            catch (Exception ex)
            {
                diagnostics.Add(Diagnostic.Create(LoadFailed, Location.None, Path.GetFileName(path), ex.Message));
            }
        }
        return generators;
    }

    /// <summary>
    /// Runs <paramref name="generators"/> over <paramref name="compilation"/> and returns the compilation
    /// with their output added. Diagnostics the generators report, and a generator that throws, are added
    /// to <paramref name="diagnostics"/>.
    /// </summary>
    public static CSharpCompilation Run(
        CSharpCompilation compilation,
        IReadOnlyList<ISourceGenerator> generators,
        IReadOnlyDictionary<string, string>? globalOptions,
        List<Diagnostic> diagnostics,
        string? generatedFilesDirectory = null)
    {
        if (generators.Count == 0) return compilation;

        var parseOptions = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions
                           ?? CSharpParseOptions.Default;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators,
            additionalTexts: ImmutableArray<AdditionalText>.Empty,
            parseOptions: parseOptions,
            optionsProvider: new OptionsProvider(globalOptions),
            // Generated trees are named under this directory, so a diagnostic in one carries an
            // absolute path, as MSBuild's diagnostic format requires (MsBuildDiagnostic).
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: false, baseDirectory: generatedFilesDirectory));

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var generatorDiagnostics);
        diagnostics.AddRange(generatorDiagnostics);

        // A generator that throws is reported by the driver as a warning (CS8785) and contributes
        // nothing. Code that depends on its output then fails with "type not found", which hides the
        // cause, so it is promoted to an error here.
        foreach (var result in driver.GetRunResult().Results)
        {
            if (result.Exception is null) continue;
            diagnostics.Add(Diagnostic.Create(GeneratorFailed, Location.None,
                result.Generator.GetGeneratorType().FullName, result.Exception.Message));
        }

        return (CSharpCompilation)updated;
    }

    /// <summary>Whether a generated tree came from a generator rather than a project file.</summary>
    public static bool IsGenerated(SyntaxTree tree, CSharpCompilation original)
        => !original.ContainsSyntaxTree(tree);

    private static readonly DiagnosticDescriptor LoadFailed = new(
        "TPS0109", "Source generator could not be loaded",
        "The analyzer assembly '{0}' could not be loaded, so no source generator in it ran: {1}",
        // A warning, not an error: a package's analyzers folder also carries diagnostic analyzers,
        // which tps does not run and which can depend on assemblies it does not have. Code that
        // needed a generator from it fails on its own, with this warning beside it.
        "Transpose", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor GeneratorFailed = new(
        "TPS0011", "Source generator failed",
        "The source generator '{0}' threw an exception and generated nothing: {1}",
        "Transpose", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly ConcurrentDictionary<string, (long length, DateTime written, ImmutableArray<ISourceGenerator> generators)> Cache
        = new(StringComparer.Ordinal);

    private static ImmutableArray<ISourceGenerator> LoadFile(string path)
    {
        var info = new FileInfo(path);
        if (Cache.TryGetValue(path, out var hit) && hit.length == info.Length && hit.written == info.LastWriteTimeUtc)
            return hit.generators;

        var loader = new Loader(Path.GetDirectoryName(path)!);
        var reference = new AnalyzerFileReference(path, loader);
        var failures = new List<string>();
        reference.AnalyzerLoadFailed += (_, e) => failures.Add(e.Message);
        var generators = reference.GetGenerators(LanguageNames.CSharp);
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("; ", failures));

        Cache[path] = (info.Length, info.LastWriteTimeUtc, generators);
        return generators;
    }

    /// <summary>
    /// Loads a generator and the assemblies beside it from bytes. Anything the compiler itself has
    /// loaded (Roslyn, the BCL) is taken from the default context, so the generator's
    /// <c>ISourceGenerator</c> is the type the driver knows.
    /// </summary>
    private sealed class Loader : IAnalyzerAssemblyLoader
    {
        private readonly Context _context;

        public Loader(string directory) => _context = new Context(directory);

        public void AddDependencyLocation(string fullPath) => _context.AddDirectory(Path.GetDirectoryName(fullPath)!);

        public Assembly LoadFromPath(string fullPath) => _context.LoadFile(fullPath);

        private sealed class Context : AssemblyLoadContext
        {
            private readonly List<string> _directories = new();
            private readonly Dictionary<string, Assembly> _loaded = new(StringComparer.OrdinalIgnoreCase);

            public Context(string directory) : base("tps source generators: " + directory, isCollectible: true)
                => _directories.Add(directory);

            public void AddDirectory(string directory)
            {
                lock (_directories)
                    if (!_directories.Contains(directory, StringComparer.Ordinal)) _directories.Add(directory);
            }

            public Assembly LoadFile(string fullPath)
            {
                lock (_loaded)
                {
                    if (_loaded.TryGetValue(fullPath, out var a)) return a;
                    using var stream = new MemoryStream(File.ReadAllBytes(fullPath));
                    a = LoadFromStream(stream);
                    _loaded[fullPath] = a;
                    return a;
                }
            }

            protected override Assembly? Load(AssemblyName name)
            {
                // The compiler's own copy wins for anything it can load (Roslyn, the BCL): a generator
                // compiled against an older Roslyn binds to this one, as it does under csc.
                try
                {
                    var fromDefault = Default.LoadFromAssemblyName(name);
                    if (fromDefault is not null) return null;
                }
                catch (FileNotFoundException) { }

                string[] dirs;
                lock (_directories) dirs = _directories.ToArray();
                foreach (var dir in dirs)
                {
                    var candidate = Path.Combine(dir, name.Name + ".dll");
                    if (File.Exists(candidate)) return LoadFile(candidate);
                }
                return null;
            }
        }
    }

    /// <summary>
    /// Options a generator reads through <c>AnalyzerConfigOptionsProvider</c>: the
    /// <c>build_property.*</c> values MSBuild would expose, as far as tps knows them. No per-file
    /// options (tps reads no .editorconfig).
    /// </summary>
    private sealed class OptionsProvider : AnalyzerConfigOptionsProvider
    {
        private readonly Options _global;
        private static readonly Options Empty = new(null);

        public OptionsProvider(IReadOnlyDictionary<string, string>? global) => _global = new Options(global);

        public override AnalyzerConfigOptions GlobalOptions => _global;
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;

        private sealed class Options : AnalyzerConfigOptions
        {
            private readonly IReadOnlyDictionary<string, string>? _values;
            public Options(IReadOnlyDictionary<string, string>? values) => _values = values;

            public override bool TryGetValue(string key, out string value)
            {
                if (_values is not null && _values.TryGetValue(key, out var v)) { value = v; return true; }
                value = null!;
                return false;
            }
        }
    }
}
