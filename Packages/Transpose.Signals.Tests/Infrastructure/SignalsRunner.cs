using System.Runtime.CompilerServices;

namespace Transpose.Signals.Tests;

/// <summary>
/// Compiles the <c>Transpose.Signals</c> package in-process (once per test run), then translates each
/// snippet against it and runs runtime + package JavaScript + snippet on Node. Generated code is
/// produced the way <c>tps</c> produces it for a consumer: the generator DLL is handed to the
/// translator as an analyzer.
/// </summary>
public static class SignalsRunner
{
    private static readonly Lazy<(string DllPath, string Javascript)> _package = new(BuildPackage, LazyThreadSafetyMode.ExecutionAndPublication);

    private static string RepoRoot([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));

    private static string PackageDir => Path.Combine(RepoRoot(), "Packages", "Transpose.Signals");

    /// <summary>The generator built by the project reference (Debug or Release, whichever is newer).</summary>
    public static string GeneratorPath
    {
        get
        {
            var candidates = new[] { "Debug", "Release" }
                .Select(c => Path.Combine(RepoRoot(), "Packages", "Transpose.Signals.Generators", "bin", c, "netstandard2.0", "Transpose.Signals.Generators.dll"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
            return candidates.FirstOrDefault()
                ?? throw new InvalidOperationException("Transpose.Signals.Generators.dll is not built.");
        }
    }

    public static async Task<string> RunAsync(string csharpCode, bool withGenerator = false)
    {
        var package = _package.Value;
        var result = new RoslynTranslator().Translate(
            new[] { ("App.cs", csharpCode) },
            CompilationBuilder.DefaultAssemblyName,
            extraReferencePaths: new[] { package.DllPath },
            preprocessorSymbols: new[] { "DEBUG", "TRACE" },
            analyzerPaths: withGenerator ? new[] { GeneratorPath } : null);

        if (!result.Success)
            throw new InvalidOperationException("Translation failed:\n" + string.Join("\n", result.Errors.Select(d => d.ToString())));

        var full = string.Join("\n", RoslynTranslator.LoadRuntime(), package.Javascript, result.Javascript);
        if (Environment.GetEnvironmentVariable("TPS_DUMP_JS") is { Length: > 0 } dump)
            File.WriteAllText(dump, full);
        return Normalize(await NodeJsRunner.RunAsync(full));
    }

    /// <summary>Translates <paramref name="csharpCode"/> and returns the errors and warnings.</summary>
    public static IReadOnlyList<Microsoft.CodeAnalysis.Diagnostic> Diagnostics(string csharpCode)
    {
        var package = _package.Value;
        var result = new RoslynTranslator().Translate(
            new[] { ("App.cs", csharpCode) },
            CompilationBuilder.DefaultAssemblyName,
            extraReferencePaths: new[] { package.DllPath },
            analyzerPaths: new[] { GeneratorPath });
        return result.Diagnostics.Where(d => d.Severity >= Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).ToList();
    }

    public static string Normalize(string output)
        => string.Join("\n", output.Trim().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Select(s => s.TrimEnd()));

    private static (string, string) BuildPackage()
    {
        var sources = Directory.EnumerateFiles(PackageDir, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains("/bin/") && !p.Contains("/obj/"))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => (path: p, text: File.ReadAllText(p)));

        var result = new RoslynTranslator().BuildAssembly(sources, "Transpose.Signals",
            extraReferencePaths: null, preprocessorSymbols: new[] { "TRANSPOSE", "TRACE" }, emitAssembly: true);
        if (result.AssemblyBytes is null || result.Javascript is null)
            throw new InvalidOperationException("Failed to build Transpose.Signals:\n" + string.Join("\n",
                result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));

        var dir = Path.Combine(Path.GetTempPath(), "transpose-signals-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var dll = Path.Combine(dir, "Transpose.Signals.dll");
        File.WriteAllBytes(dll, result.AssemblyBytes);
        return (dll, result.Javascript);
    }
}

/// <summary>Base class: run a snippet and compare its console output.</summary>
public abstract class SignalsTestBase
{
    protected static async Task Run(string csharpCode, string expected, bool withGenerator = false)
    {
        var actual = await SignalsRunner.RunAsync(csharpCode, withGenerator);
        var want = SignalsRunner.Normalize(expected);
        if (!string.Equals(want, actual, StringComparison.Ordinal))
            Assert.Fail($"Output changed.\n\n--- expected ---\n{want}\n\n--- actual ---\n{actual}\n");
    }

    /// <summary>Wraps statements in a <c>Main</c> with the usual usings. <c>await Tick()</c> waits for
    /// the scheduled flush (one macrotask, after every microtask).</summary>
    protected static string Program(string body, string members = "") => $$"""
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Transpose;
using Transpose.Signals;

public static class Program
{
    static Task Tick() => Task.Delay(1);

    {{members}}

    public static async Task Main()
    {
        {{body}}
    }
}
""";
}
