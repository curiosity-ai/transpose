using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Transpose.Translator.Tests
{
    /// <summary>
    /// An inline variable (<c>out var v</c>, <c>o is string s</c>) in an expression-bodied lambda or
    /// local function belongs to that function. Its name was tracked against the enclosing block, so a
    /// sibling body reusing the name got no declaration ("v is not defined"), and a lambda that is
    /// itself the body of another lambda had its variable declared in the outer one, shared by all calls.
    /// </summary>
    [TestClass]
    public class InlineVarFunctionScopeTests : TranslatorTestBase
    {
        private Task RunBody(string body) => RunTest(
            """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading.Tasks;

            public class Program
            {
                static Dictionary<string, string> d = new Dictionary<string, string> { { "a", "1" }, { "b", "2" } };

                public static async Task Main()
                {
                    await Task.CompletedTask;
            """ + body + """

                    Console.WriteLine("<<DONE>>");
                }
            }
            """, waitForOutput: "<<DONE>>");

        [TestMethod]
        public Task OutVar_SameNameInSiblingLambdas() => RunBody("""
            Func<string, string> first  = k => d.TryGetValue(k, out var v) ? v : null;
            Func<string, string> second = k => d.TryGetValue(k, out var v) ? v : null;
            Console.WriteLine(first("a"));
            Console.WriteLine(second("b"));

            var r = "";
            Action<string> third  = k => r += d.TryGetValue(k, out var v) ? v : "-";
            Action<string> fourth = k => r += d.TryGetValue(k, out var v) ? v : "-";
            third("a"); fourth("b");
            Console.WriteLine(r);

            Console.WriteLine(string.Join(",", new[] { "a", "b", "c" }
                .Where(k => d.TryGetValue(k, out var v) && v != "9")
                .Select(k => d.TryGetValue(k, out var v) ? v : null)));
            """);

        [TestMethod]
        public Task PatternVar_SameNameInSiblingLambdas() => RunBody("""
            Func<object, string> p1 = o => o is string s ? s : null;
            Func<object, string> p2 = o => o is string s ? s : null;
            Console.WriteLine(p1("x") + p2("y"));
            """);

        [TestMethod]
        public Task SiblingLambdasInLoop() => RunBody("""
            for (var i = 0; i < 2; i++)
            {
                Func<string, string> a = k => d.TryGetValue(k, out var v) ? v : null;
                Func<object, string> b = o => o is string v ? v : null;
                Console.WriteLine(a("a") + b("b"));
            }
            """);

        [TestMethod]
        public Task SiblingLambdas_DoNotShareACapturedVariable() => RunBody("""
            Func<string, Func<string>> capture = k => d.TryGetValue(k, out var v) ? () => v : (Func<string>)null;
            Func<string, string>       other   = k => d.TryGetValue(k, out var v) ? v : null;
            var captured = capture("a");
            other("b");
            Console.WriteLine(captured());
            """);

        [TestMethod]
        public Task NestedLambda_EachInnerCallHasItsOwnVariable() => RunBody("""
            Func<Func<string, Func<string>>> outVar  = () => k => d.TryGetValue(k, out var h) ? () => h : (Func<string>)null;
            Func<Func<object, Func<string>>> pattern = () => o => o is string h ? () => h : (Func<string>)null;
            var inner = outVar();
            var x = inner("a");
            var y = inner("b");
            Console.WriteLine(x() + y());

            var innerPattern = pattern();
            var p = innerPattern("p");
            var q = innerPattern("q");
            Console.WriteLine(p() + q());
            """);

        [TestMethod]
        public Task AsyncLambdas() => RunBody("""
            Func<string, Task<string>> first  = async k => d.TryGetValue(await Task.FromResult(k), out var v) ? v : null;
            Func<string, Task<string>> second = async k => d.TryGetValue(await Task.FromResult(k), out var v) ? v : null;
            Console.WriteLine(await first("a") + await second("b"));

            // Both inner calls are in flight at once: a shared variable would read "2" twice.
            Func<Func<string, Task<string>>> nested = () => async k => d.TryGetValue(k, out var h) && await Task.FromResult(true) ? h : null;
            var inner = nested();
            var t1 = inner("a");
            var t2 = inner("b");
            Console.WriteLine(await t1 + await t2);
            """);

        [TestMethod]
        public Task LocalFunctions_InNestedBlock() => RunBody("""
            {
                string A(string k) => d.TryGetValue(k, out var v) ? v : null;
                string B(string k) => d.TryGetValue(k, out var v) ? v : null;
                Console.WriteLine(A("a") + B("b"));
            }

            Func<string, Func<string>> F() => k => d.TryGetValue(k, out var v) ? () => v : (Func<string>)null;
            var inner = F();
            var x = inner("a");
            var y = inner("b");
            Console.WriteLine(x() + y());
            """);

        [TestMethod]
        public Task LocalFunction_InSwitchSection_ShadowingALocal() => RunBody("""
            for (var i = 0; i < 1; i++)
            {
                switch (i)
                {
                    case 0:
                        var v = "x";
                        string F(string k) => d.TryGetValue(k, out var v) ? v : null;
                        Console.WriteLine(v + F("a") + v);
                        break;
                }
            }
            """);
    }
}
