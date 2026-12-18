namespace Transpose.Signals.Tests;

[TestClass]
public class SelectorTests : SignalsTestBase
{
    [TestMethod]
    public async Task OnlyTheOldAndTheNewKeyRerun()
    {
        await Run(Program("""
            var selected = new State<int>(1);
            var selector = new Selector<int>(() => selected.Value);
            var runs = new int[5];
            for (var i = 0; i < 5; i++)
            {
                var id = i;
                new Watch(() => { runs[id]++; selector.IsSelected(id); });
            }
            selected.Value = 3;
            await Tick();
            Console.WriteLine(string.Join(",", runs));
            selected.Value = 3;
            await Tick();
            Console.WriteLine(string.Join(",", runs));
            selected.Value = 0;
            await Tick();
            Console.WriteLine(string.Join(",", runs));
            """), """
            1,2,1,2,1
            1,2,1,2,1
            2,2,1,3,1
            """);
    }

    [TestMethod]
    public async Task AnswersFromTheCurrentValueBeforeTheFlush()
    {
        await Run(Program("""
            var selected = new State<string>("a");
            var selector = new Selector<string>(() => selected.Value);
            var w = new Watch(() => selector.IsSelected("b"));
            selected.Value = "b";
            Console.WriteLine(selector.IsSelected("b") + " " + selector.IsSelected("a"));
            var c = new Computed<bool>(() => selector.IsSelected("b"));
            Console.WriteLine(c.Value);
            selected.Value = null;
            await Tick();
            Console.WriteLine(selector.IsSelected("b") + " " + selector.IsSelected(null));
            """), """
            True False
            True
            False True
            """);
    }

    [TestMethod]
    public async Task UnreadKeysAreDroppedAndDisposeStopsNotifications()
    {
        await Run(Program("""
            var selected = new State<int>(0);
            var selector = new Selector<int>(() => selected.Value);
            var scope = Scope.Root();
            var runs = 0;
            scope.Run(() => new Watch(() => { runs++; selector.IsSelected(7); }));
            Console.WriteLine("keys " + selector.WatchedKeys);
            scope.Dispose();
            selected.Value = 7;
            await Tick();
            Console.WriteLine("keys " + selector.WatchedKeys + " runs " + runs);
            var w = new Watch(() => { runs++; selector.IsSelected(7); });
            selector.Dispose();
            selected.Value = 1;
            await Tick();
            Console.WriteLine("runs " + runs + " " + selector.IsSelected(1));
            """), """
            keys 1
            keys 0 runs 1
            runs 2 True
            """);
    }

    [TestMethod]
    public async Task TheSelectorIsDisposedWithItsOwner()
    {
        await Run(Program("""
            var selected = new State<int>(0);
            Selector<int> selector = null;
            var scope = Scope.Root();
            scope.Run(() => selector = new Selector<int>(() => selected.Value));
            var runs = 0;
            var w = new Watch(() => { runs++; selector.IsSelected(1); });
            scope.Dispose();
            selected.Value = 1;
            await Tick();
            Console.WriteLine("runs " + runs + " " + selector.IsSelected(1));
            """), """
            runs 1 True
            """);
    }
}
