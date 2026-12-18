using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Transpose.Translator.Tests
{
    /// <summary>
    /// Caller-information attributes: <c>[CallerMemberName]</c>, <c>[CallerLineNumber]</c>,
    /// <c>[CallerFilePath]</c> and <c>[CallerArgumentExpression]</c>. The C# compiler fills an omitted
    /// argument for such a parameter at the call site, so the emitted call has to carry that value; the
    /// callee's own default (usually null) is only what an explicit-default parameter would get.
    /// </summary>
    [TestClass]
    public class CallerInfoTests : TranslatorTestBase
    {
        [TestMethod]
        public async Task CallerMemberNameIsTheCallingMember()
        {
            await RunTest("""
                using System;
                using System.Runtime.CompilerServices;

                public class Program
                {
                    static string Who([CallerMemberName] string name = null) => name ?? "<null>";
                    static string Prop => Who();
                    static void Work() => Console.WriteLine(Who());
                    public static void Main()
                    {
                        Console.WriteLine(Who());
                        Console.WriteLine(Prop);
                        Work();
                        Console.WriteLine(Who("explicit"));
                    }
                }
                """);
        }

        [TestMethod]
        public async Task CallerLineNumberIsTheCallLine()
        {
            await RunTest("""
                using System;
                using System.Runtime.CompilerServices;

                public class Program
                {
                    static int Line([CallerLineNumber] int line = 0) => line;
                    public static void Main()
                    {
                        Console.WriteLine(Line());
                        Console.WriteLine(Line());
                    }
                }
                """);
        }

        [TestMethod]
        public async Task CallerArgumentExpressionIsTheArgumentText()
        {
            await RunTest("""
                using System;
                using System.Runtime.CompilerServices;

                public class Program
                {
                    static string Expr<T>(T value, [CallerArgumentExpression("value")] string text = null) => text ?? "<null>";
                    static string Two(int a, int b, [CallerArgumentExpression(nameof(b))] string bText = "") => bText;
                    public static void Main()
                    {
                        var count = 3;
                        Console.WriteLine(Expr(count));
                        Console.WriteLine(Expr(count + 1));
                        Console.WriteLine(Expr("s".Length));
                        Console.WriteLine(Two(1, count * 2));
                        Console.WriteLine(Expr(count, "given"));
                    }
                }
                """);
        }

        [TestMethod]
        public async Task CallerArgumentExpressionInAConstructorAndAnExtension()
        {
            await RunTest("""
                using System;
                using System.Runtime.CompilerServices;

                public class Named
                {
                    public string Name;
                    public Named(int value, [CallerArgumentExpression("value")] string name = null) { Name = name; }
                }

                public static class Ext
                {
                    public static string Describe(this int value, [CallerArgumentExpression("value")] string text = null) => text;
                }

                public class Program
                {
                    public static void Main()
                    {
                        var total = 4;
                        Console.WriteLine(new Named(total).Name);
                        Console.WriteLine(total.Describe());
                    }
                }
                """);
        }

        [TestMethod]
        public async Task CallerInfoThroughBaseCallsOutArgumentsAndNamedArguments()
        {
            await RunTest("""
                using System;
                using System.Runtime.CompilerServices;

                public class Base
                {
                    public string Seen;
                    public Base(int v, [CallerArgumentExpression("v")] string text = null, [CallerMemberName] string member = null)
                    { Seen = text + "|" + member; }
                }
                public class Derived : Base
                {
                    public Derived(int x) : base(x * 2) { }
                }
                public class Primary(int y) : Base(y + 1);

                public class Program
                {
                    static bool Try(int value, out int doubled, int unused = 7, [CallerArgumentExpression("value")] string text = null)
                    {
                        doubled = value * 2;
                        Console.WriteLine(text + " " + unused);
                        return true;
                    }
                    static string Named(int a, int b = 5, [CallerMemberName] string who = null, [CallerArgumentExpression("a")] string aText = null)
                        => a + "," + b + "," + who + "," + aText;

                    public static void Main()
                    {
                        Console.WriteLine(new Derived(3).Seen);
                        Console.WriteLine(new Primary(4).Seen);
                        var n = 21;
                        Try(n, out var d);
                        Console.WriteLine(d);
                        Console.WriteLine(Named(b: 9, a: n));
                        Console.WriteLine(Named(n));
                    }
                }
                """);
        }
    }
}
