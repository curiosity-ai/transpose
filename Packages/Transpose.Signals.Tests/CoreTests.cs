namespace Transpose.Signals.Tests;

[TestClass]
public class CoreTests : SignalsTestBase
{
    [TestMethod]
    public async Task WriteIsReadableAtOnceAndWatchesRunOncePerFlush()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var b = new State<int>(10);
            var runs = 0;
            var w = new Watch(() => { runs++; Console.WriteLine("watch " + a.Value + " " + b.Value); });
            a.Value = 2;
            Console.WriteLine("read " + a.Value);
            b.Value = 20;
            a.Value = 3;
            Console.WriteLine("before flush runs=" + runs);
            await Tick();
            Console.WriteLine("after flush runs=" + runs);
            a.Value = 3;
            await Tick();
            Console.WriteLine("same value runs=" + runs);
            """), """
            watch 1 10
            read 2
            before flush runs=1
            watch 3 20
            after flush runs=2
            same value runs=2
            """);
    }

    [TestMethod]
    public async Task ComputedIsLazyAndNeverStale()
    {
        await Run(Program("""
            var a = new State<int>(2);
            var computes = 0;
            var sq = new Computed<int>(() => { computes++; return a.Value * a.Value; });
            Console.WriteLine("created computes=" + computes);
            Console.WriteLine(sq.Value + " computes=" + computes);
            Console.WriteLine(sq.Value + " computes=" + computes);
            a.Value = 3;
            Console.WriteLine(sq.Value + " computes=" + computes);
            await Task.CompletedTask;
            """), """
            created computes=0
            4 computes=1
            4 computes=1
            9 computes=2
            """);
    }

    [TestMethod]
    public async Task EqualComputedResultStopsPropagation()
    {
        await Run(Program("""
            var n = new State<int>(1);
            var parity = new Computed<bool>(() => n.Value % 2 == 0);
            var runs = 0;
            var w = new Watch(() => { runs++; Console.WriteLine("even=" + parity.Value); });
            n.Value = 3;
            await Tick();
            Console.WriteLine("runs=" + runs);
            n.Value = 4;
            await Tick();
            Console.WriteLine("runs=" + runs);
            """), """
            even=False
            runs=1
            even=True
            runs=2
            """);
    }

    [TestMethod]
    public async Task DiamondRunsOnceWithConsistentValues()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var b = new Computed<int>(() => a.Value + 1);
            var c = new Computed<int>(() => a.Value * 10);
            var w = new Watch(() => Console.WriteLine(b.Value + "," + c.Value));
            a.Value = 2;
            await Tick();
            """), """
            2,10
            3,20
            """);
    }

    [TestMethod]
    public async Task DynamicDependenciesAreDropped()
    {
        await Run(Program("""
            var useA = new State<bool>(true);
            var a = new State<string>("a");
            var b = new State<string>("b");
            var w = new Watch(() => Console.WriteLine(useA.Value ? a.Value : b.Value));
            useA.Value = false;
            await Tick();
            Console.WriteLine("a observers=" + a.ObserverCount + " b observers=" + b.ObserverCount);
            a.Value = "a2";
            await Tick();
            b.Value = "b2";
            await Tick();
            """), """
            a
            b
            a observers=0 b observers=1
            b2
            """);
    }

    [TestMethod]
    public async Task UntrackReadsWithoutDepending()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var b = new State<int>(1);
            var w = new Watch(() => Console.WriteLine(a.Value + "+" + Signals.Untrack(() => b.Value)));
            b.Value = 2;
            await Tick();
            a.Value = 2;
            await Tick();
            """), """
            1+1
            2+2
            """);
    }

    [TestMethod]
    public async Task DisposingAScopeStopsEverythingInIt()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var scope = Scope.Root("screen");
            scope.Run(() =>
            {
                var doubled = new Computed<int>(() => a.Value * 2);
                new Watch(() => Console.WriteLine("watch " + doubled.Value));
                Signals.OnCleanup(() => Console.WriteLine("cleanup"));
            });
            Console.WriteLine("observers=" + a.ObserverCount);
            scope.Dispose();
            Console.WriteLine("observers=" + a.ObserverCount);
            a.Value = 5;
            await Tick();
            Console.WriteLine("done");
            """), """
            watch 2
            observers=1
            cleanup
            observers=0
            done
            """);
    }

    [TestMethod]
    public async Task WatchRerunDisposesWhatThePreviousRunCreated()
    {
        await Run(Program("""
            var outer = new State<int>(1);
            var inner = new State<int>(1);
            var w = new Watch(() =>
            {
                var o = outer.Value;
                Signals.OnCleanup(() => Console.WriteLine("cleanup outer " + o));
                new Watch(() => Console.WriteLine("inner " + o + "/" + inner.Value));
            });
            inner.Value = 2;
            await Tick();
            outer.Value = 2;
            inner.Value = 3;
            await Tick();
            Console.WriteLine("inner observers=" + inner.ObserverCount);
            w.Dispose();
            Console.WriteLine("inner observers=" + inner.ObserverCount);
            """), """
            inner 1/1
            inner 1/2
            cleanup outer 1
            inner 2/3
            inner observers=1
            cleanup outer 2
            inner observers=0
            """);
    }

    [TestMethod]
    public async Task ErrorsGoToTheNearestScopeWithAHandler()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var scope = Scope.Root().OnError(e => Console.WriteLine("caught: " + e.Message));
            scope.Run(() => new Watch(() => { if (a.Value > 1) throw new InvalidOperationException("too big " + a.Value); Console.WriteLine("ok " + a.Value); }));
            a.Value = 2;
            await Tick();
            a.Value = 1;
            await Tick();
            Signals.SetUnhandledErrorHandler(e => Console.WriteLine("unhandled: " + e.Message));
            var c = new Computed<int>(() => throw new Exception("boom"));
            try { var _ = c.Value; } catch (Exception e) { Console.WriteLine("read threw: " + e.Message); }
            var w = new Watch(() => Console.WriteLine(c.Value));
            """), """
            ok 1
            caught: too big 2
            ok 1
            read threw: boom
            unhandled: boom
            """);
    }

    [TestMethod]
    public async Task UnobservedComputedReleasesItsSources()
    {
        await Run(Program("""
            var a = new State<int>(1);
            var c = new Computed<int>(() => a.Value + 1);
            var w = new Watch(() => Console.WriteLine("w " + c.Value));
            Console.WriteLine("a observers=" + a.ObserverCount);
            w.Dispose();
            Console.WriteLine("a observers=" + a.ObserverCount + " c observers=" + c.ObserverCount);
            a.Value = 5;
            Console.WriteLine("read " + c.Value);
            await Task.CompletedTask;
            """), """
            w 2
            a observers=1
            a observers=0 c observers=0
            read 6
            """);
    }

    [TestMethod]
    public async Task AWatchThatKeepsWritingWhatItReadsIsStoppedAndReported()
    {
        await Run(Program("""
            var a = new State<int>(0);
            var other = new State<int>(0);
            var scope = Scope.Root("screen").OnError(e => Console.WriteLine("boundary: " + e.Message));
            scope.Run(() => new Watch(() => a.Value = a.Value + 1, "loop"));
            var w = new Watch(() => Console.WriteLine("other " + other.Value));
            other.Value = 1;
            await Tick();
            Console.WriteLine("a stopped at " + a.Value);
            other.Value = 2;
            await Tick();
            Console.WriteLine("a still " + a.Value);
            """), """
            other 0
            other 1
            boundary: Transpose.Signals: 'loop' kept changing a value it depends on (100 runs of it in one flush); it is stopped until a value it reads changes again.
            a stopped at 101
            other 2
            a still 101
            """);
    }

    [TestMethod]
    public async Task ComputedReadingItselfThrows()
    {
        await Run(Program("""
            Computed<int> c = null;
            c = new Computed<int>(() => c.Value + 1, name: "loop");
            try { var _ = c.Value; } catch (InvalidOperationException e) { Console.WriteLine(e.Message); }
            await Task.CompletedTask;
            """), """
            Transpose.Signals: 'loop' reads itself while it computes.
            """);
    }

    [TestMethod]
    public async Task NamesComeFromTheCallSite()
    {
        await Run(Program("""
            var count = new State<int>(0);
            var named = new State<int>(0, name: "explicit");
            var doubled = new Computed<int>(() => count.Value * 2);
            var w = new Watch(() => Console.WriteLine(doubled.Value));
            Console.WriteLine(count.Name);
            Console.WriteLine(named.Name);
            Console.WriteLine(doubled.Name);
            Console.WriteLine(w.Name);
            await Task.CompletedTask;
            """), """
            0
            Main:17
            explicit
            () => count.Value * 2
            () => Console.WriteLine(doubled.Value)
            """);
    }

    [TestMethod]
    public async Task EveryReadableValueGoesThroughIReadable()
    {
        await Run(Program("""
            var s = new State<int>(2);
            IReadable<int> a = s;
            IReadable<int> b = new Computed<int>(() => s.Value * 10);
            IReadable<object> c = new State<string>("x");
            var w = new Watch(() => Console.WriteLine("watch " + a.Value + " " + b.Value + " " + c.Value));
            s.Value = 3;
            Console.WriteLine("peek " + a.Peek() + " " + b.Peek());
            await Tick();
            Console.WriteLine(a is IReadable<int>);
            """), """
            watch 2 20 x
            peek 3 30
            watch 3 30 x
            True
            """);
    }
}
