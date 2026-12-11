using System.Linq;
using System.Threading.Tasks;
using Transpose.Compiler;
using Transpose.Translator;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Transpose.Translator.Tests
{
    /// <summary>
    /// C#'s <c>??</c> binds looser than <c>&amp;&amp;</c> / <c>||</c>, but JavaScript refuses
    /// <c>??</c> mixed bare with either (an early SyntaxError) — so <c>a ?? b &amp;&amp; c</c> is
    /// valid C# whose naive emission does not even parse (the whole bundle dies at load). The
    /// emitter parenthesizes the <c>??</c> operands, which also shields operands whose emission is
    /// opaque text (Script.Write, [Template] members).
    /// </summary>
    [TestClass]
    public class CoalescePrecedenceTests : TranslatorTestBase
    {
        [TestMethod]
        public async Task CoalesceWithLogicalOperandParses()
        {
            var code = """
using System;

public class Program
{
    public static void Main()
    {
        bool? maybe = null;
        bool y = true;
        bool z = false;

        Console.WriteLine(maybe ?? y && z);
        Console.WriteLine(maybe ?? y || z);

        maybe = true;
        Console.WriteLine(maybe ?? y && z);

        bool? a = null;
        bool? b = null;
        Console.WriteLine(a ?? b ?? y || z);

        string s = null;
        Console.WriteLine(s ?? (y ? "left" : "right"));
    }
}
""";
            await RunTest(code);
        }

        /// <summary>
        /// A parenthesized bool operand of <c>??</c>. The minifier (NUglify) strips the parentheses
        /// from <c>a ?? (b &amp;&amp; c)</c>, leaving <c>a??b&amp;&amp;c</c>, which JavaScript refuses;
        /// the emitter writes <c>a ?? !!(b &amp;&amp; c)</c>, which the minifier leaves alone.
        /// </summary>
        [TestMethod]
        public async Task ParenthesizedLogicalOperandOfCoalesceSurvivesMinification()
        {
            var code = """
using System;

public class Program
{
    static bool? Maybe(bool? v) => v;

    public static void Main()
    {
        bool? none = null;
        bool? some = false;
        int w = 5;
        Console.WriteLine(none ?? (w > 0 && w < 10));
        Console.WriteLine(none ?? (w > 9 || w < 3));
        Console.WriteLine(some ?? (w > 0 && w < 10));
        Console.WriteLine(Maybe(null) ?? (w > 0 && w < 10));
    }
}
""";
            await RunTest(code);
        }

        private const string MinifiedShapes = """
using System;
using System.Collections.Generic;

public class Program
{
    static bool? Maybe(bool? v) => v;
    static int[] Pick(bool? v, int w) => new[] { 1, 2, 3 };

    public static void Main()
    {
        bool? none = null;
        bool? some = false;
        int w = 5;

        // plain, in a string interpolation, in an index, as an argument, in a lambda
        Console.WriteLine(none ?? (w > 0 && w < 10));
        Console.WriteLine(none ?? (w > 9 || w < 3));
        Console.WriteLine(some ?? (w > 0 && w < 10));
        Console.WriteLine($"{none ?? (w > 0 && w < 10)}");
        Console.WriteLine(Pick(none, w)[(none ?? (w > 0 && w < 10)) ? 1 : 0]);
        Func<bool?, bool> f = v => v ?? (w > 0 && w < 10);
        Console.WriteLine(f(null));
        Console.WriteLine(f(false));

        // nested and compound
        bool? other = null;
        Console.WriteLine(none ?? other ?? (w > 0 && w < 10));
        Console.WriteLine((none ?? (w > 0 && w < 10)) && (some ?? (w < 0 || w > 3)));

        // ??= with a logical right side
        bool? slot = null;
        slot ??= w > 0 && w < 10;
        Console.WriteLine(slot == true);
        bool? kept = false;
        kept ??= w > 0 && w < 10;
        Console.WriteLine(kept == true);
        Console.WriteLine("<<DONE>>");
    }
}
""";

        /// <summary>
        /// The formatted output was always valid here; the bug existed after minification only, so the
        /// same program is minified and run against native .NET.
        /// </summary>
        [TestMethod]
        public async Task LogicalOperandOfCoalesceMatchesDotNetAfterMinification()
        {
            var result = new RoslynTranslator().Translate(
                new[] { ("App.cs", MinifiedShapes) },
                CompilationBuilder.DefaultAssemblyName,
                extraReferencePaths: null,
                preprocessorSymbols: new[] { "DEBUG", "TRACE" });

            Assert.IsTrue(result.Success,
                "translation failed:\n" + string.Join("\n", result.Errors.Select(d => d.GetMessage())));

            var full     = RoslynTranslator.LoadRuntime() + "\n" + result.Javascript!;
            var minified = JsMinifier.Minify(full, "app.js");

            var expected = RoslynNativeRunner.CompileAndRun(MinifiedShapes);
            var actual   = await NodeJsRunner.RunAsync(minified);

            Assert.AreEqual(Lines(expected), Lines(actual),
                "minified output disagrees with .NET while the formatted output agrees");
        }

        private static string Lines(string output) => string.Join("\n", output.Trim()
            .Split(new[] { "\r\n", "\r", "\n" }, System.StringSplitOptions.None)
            .Select(x => x.TrimEnd()));
    }
}
