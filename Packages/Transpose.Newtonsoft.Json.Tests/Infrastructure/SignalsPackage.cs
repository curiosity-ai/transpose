using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Transpose.Translator.Tests;

/// <summary>
/// Compiles <c>Transpose.Signals</c> in-process, once per test run, for the snippets that read and write
/// <c>State&lt;T&gt;</c> / <c>StateList&lt;T&gt;</c> members. Shared by both JSON test suites.
/// </summary>
public static class SignalsPackage
{
    private static readonly Lazy<(string DllPath, string Javascript)> _package = new(Build, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string DllPath => _package.Value.DllPath;

    public static string Javascript => _package.Value.Javascript;

    private static string RepoRoot([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));

    private static (string, string) Build()
    {
        var dir = Path.Combine(RepoRoot(), "Packages", "Transpose.Signals");
        var sources = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Replace('\\', '/').Contains("/bin/") && !p.Replace('\\', '/').Contains("/obj/"))
            .Select(p => (path: p, text: File.ReadAllText(p)));

        var result = new RoslynTranslator().BuildAssembly(sources, "Transpose.Signals",
            extraReferencePaths: null, preprocessorSymbols: new[] { "TRANSPOSE", "TRACE" }, emitAssembly: true);
        if (result.AssemblyBytes is null || result.Javascript is null)
            throw new InvalidOperationException("Failed to build Transpose.Signals:\n" + string.Join("\n",
                result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));

        var outDir = Path.Combine(Path.GetTempPath(), "transpose-json-signals", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        var dll = Path.Combine(outDir, "Transpose.Signals.dll");
        File.WriteAllBytes(dll, result.AssemblyBytes);
        return (dll, result.Javascript);
    }
}
