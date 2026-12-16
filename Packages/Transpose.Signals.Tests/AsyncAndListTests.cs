namespace Transpose.Signals.Tests;

[TestClass]
public class AsyncAndListTests : SignalsTestBase
{
    [TestMethod]
    public async Task AsyncStateLoadsKeepsTheLastValueAndIgnoresStaleResults()
    {
        await Run(Program("""
            var id = new State<int>(1);
            var user = new AsyncState<string>(async ct =>
            {
                var current = id.Value;
                await Task.Delay(current == 2 ? 30 : 5);
                if (ct.IsCancellationRequested) Console.WriteLine("cancelled " + current);
                return "user" + current;
            }, initial: "none");
            var w = new Watch(() => Console.WriteLine("value=" + user.Value + " loading=" + user.IsLoading));
            await Task.Delay(20);
            id.Value = 2;
            await Tick();
            id.Value = 3;
            await Task.Delay(60);
            Console.WriteLine("final=" + user.Peek() + " hasValue=" + user.HasValue);
            """), """
            value=none loading=True
            value=user1 loading=False
            value=user1 loading=True
            value=user3 loading=False
            cancelled 2
            final=user3 hasValue=True
            """);
    }

    [TestMethod]
    public async Task AsyncErrorsGoToTheErrorHandlerAndRefetchRecovers()
    {
        await Run(Program("""
            var fail = true;
            var data = new AsyncState<int>(async () => { await Task.Delay(1); if (fail) throw new Exception("offline"); return 42; });
            var scope = Scope.Root().OnError(e => Console.WriteLine("error: " + e.Message));
            scope.Run(() => new Watch(() => Console.WriteLine("value " + data.Value)));
            await Task.Delay(20);
            Console.WriteLine("Error=" + data.Error?.Message);
            fail = false;
            data.Refetch();
            await Task.Delay(20);
            Console.WriteLine("Error=" + (data.Error == null ? "null" : data.Error.Message));
            """), """
            value 0
            error: offline
            Error=offline
            value 42
            Error=null
            """);
    }

    [TestMethod]
    public async Task APendingScopeCountsFirstLoadsOnly()
    {
        await Run(Program("""
            var key = new State<int>(1);
            var data = new AsyncState<int>(async () => { var k = key.Value; await Task.Delay(5); return k * 10; });
            var boundary = Scope.Root("boundary").TrackPending();
            new Watch(() => Console.WriteLine("pending=" + boundary.IsPending));
            boundary.Run(() => new Watch(() => Console.WriteLine("value=" + data.Value)));
            await Task.Delay(20);
            key.Value = 2;
            await Task.Delay(20);
            """), """
            pending=False
            value=0
            pending=True
            pending=False
            value=10
            value=20
            """);
    }

    [TestMethod]
    public async Task StateListNotifiesOncePerChange()
    {
        await Run(Program("""
            var list = new StateList<string>(new[] { "a", "b" });
            var w = new Watch(() => Console.WriteLine(string.Join(",", list) + " (" + list.Count + ")"));
            list.Add("c");
            list.Move(0, 2);
            await Tick();
            list.Clear();
            await Tick();
            list.Clear();
            await Tick();
            """), """
            a,b (2)
            b,c,a (3)
             (0)
            """);
    }

    [TestMethod]
    public async Task MapKeyedKeepsRowsWhoseKeyStays()
    {
        await Run(Program("""
            var list = new StateList<string>(new[] { "a", "b", "c" });
            var root = Scope.Root();
            Computed<IReadOnlyList<string>> rows = null;
            root.Run(() =>
            {
                rows = Signals.MapKeyed(() => list, s => s, s =>
                {
                    Console.WriteLine("map " + s);
                    Signals.OnCleanup(() => Console.WriteLine("drop " + s));
                    return s.ToUpperInvariant();
                });
                new Watch(() => Console.WriteLine("rows " + string.Join(",", rows.Value)));
            });
            list.Remove("b");
            list.Insert(0, "d");
            await Tick();
            root.Dispose();
            """), """
            map a
            map b
            map c
            rows A,B,C
            map d
            drop b
            rows D,A,C
            drop d
            drop a
            drop c
            """);
    }
}
