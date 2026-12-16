namespace Transpose.Signals.Tests;

[TestClass]
public class GeneratorTests : SignalsTestBase
{
    private const string Models = """
        public partial class Cart
        {
            [Signal] public partial int Count { get; set; }
            [Signal] public partial decimal Price { get; private set; }
            [Memo] public partial decimal Total { get; }
            private decimal ComputeTotal() => Count * Price;
            [Memo(nameof(Describe))] public partial string Label { get; }
            private string Describe() => Count + " x " + Price;
            public void SetPrice(decimal p) => Price = p;
            public Cart() { Price = 2; }
        }

        [Store]
        public partial class Settings
        {
            public partial string Theme { get; set; }
            public partial bool Dark { get; set; }
            public string Plain { get; set; }
        }

        namespace Shop.Nested
        {
            public partial class Outer<T>
            {
                public partial class Inner
                {
                    [Signal] public partial T Item { get; set; }
                }
            }
        }
        """;

    [TestMethod]
    public async Task GeneratedPropertiesAreReactive()
    {
        await Run(Program("""
            var cart = new Cart();
            var w = new Watch(() => Console.WriteLine(cart.Label + " = " + cart.Total));
            cart.Count = 3;
            await Tick();
            cart.SetPrice(5);
            await Tick();
            Console.WriteLine(cart.CountState.Name + " / " + cart.TotalComputed.Name);
            var settings = new Settings { Theme = "light" };
            new Watch(() => Console.WriteLine("theme " + settings.Theme + " dark=" + settings.Dark));
            settings.Dark = true;
            await Tick();
            Console.WriteLine(settings.ThemeState.Name);
            var inner = new Shop.Nested.Outer<string>.Inner { Item = "x" };
            Console.WriteLine(inner.ItemState.Value + " " + inner.ItemState.Name);
            """) + Models, """
            0 x 2 = 0
            3 x 2 = 6
            3 x 5 = 15
            Cart.Count / Cart.Total
            theme light dark=False
            theme light dark=True
            Settings.Theme
            x Inner.Item
            """, withGenerator: true);
    }

    [TestMethod]
    public void MisuseIsReported()
    {
        var diagnostics = SignalsRunner.Diagnostics("""
            using Transpose.Signals;
            public partial class Bad
            {
                [Signal] public int NotPartial { get; set; }
                [Memo] public partial int WithSetter { get; set; }
                [Signal] public partial int GetOnly { get; }
            }
            """);
        var ids = diagnostics.Select(d => d.Id).Where(id => id.StartsWith("TPSSIG")).OrderBy(id => id).ToList();
        CollectionAssert.AreEqual(new[] { "TPSSIG001", "TPSSIG002", "TPSSIG004" }, ids,
            string.Join("\n", diagnostics.Select(d => d.ToString())));
    }
}
