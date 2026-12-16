using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Transpose.Translator.Tests
{
    /// <summary>
    /// C# 13 partial properties and indexers. The defining half has bodiless accessors and is the
    /// symbol every use binds to; the bodies are on the implementing half. Reading the defining half's
    /// syntax made a partial property look like an auto-property, so its implementation was dropped and
    /// the property became a plain slot. Source generators produce exactly this shape.
    /// </summary>
    [TestClass]
    public class PartialPropertyTests : TranslatorTestBase
    {
        [TestMethod]
        public async Task PartialPropertiesRunTheirImplementation()
        {
            await RunTest("""
                using System;

                public partial class P
                {
                    public partial int X { get; set; }
                    public static partial string S { get; set; }
                    public partial int this[int i] { get; }
                    public virtual partial int V { get; }
                    public partial int Field { get; set; }
                }

                public partial class P
                {
                    private int _x = 5;
                    private static string _s = "s";
                    public partial int X { get => _x * 10; set => _x = value; }
                    public static partial string S { get => _s + "!"; set => _s = value; }
                    public partial int this[int i] { get => i * 3; }
                    public virtual partial int V => 7;
                    public partial int Field { get => field + 1; set => field = value * 2; }
                }

                public class Q : P { public override int V => base.V + 1; }

                public class Program
                {
                    public static void Main()
                    {
                        var p = new P();
                        Console.WriteLine(p.X);
                        p.X = 2;
                        Console.WriteLine(p.X);
                        Console.WriteLine(P.S);
                        P.S = "t";
                        Console.WriteLine(P.S);
                        Console.WriteLine(p[4]);
                        Console.WriteLine(new Q().V);
                        p.Field = 4;
                        Console.WriteLine(p.Field);
                    }
                }
                """);
        }
    }
}
