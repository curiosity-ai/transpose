namespace Transpose.Signals.Tests;

[TestClass]
public class DerivedTests : SignalsTestBase
{
    [TestMethod]
    public async Task LinkedStateFollowsItsSourceUntilWrittenAndResetsOnChange()
    {
        await Run(Program("""
            var options = new State<string>("a,b");
            var selected = new LinkedState<string>(() => options.Value.Split(',')[0]);
            var seen = new List<string>();
            new Watch(() => seen.Add(selected.Value));
            Console.WriteLine(selected.Value + " " + selected.IsOverridden);
            selected.Value = "b";
            Console.WriteLine(selected.Value + " " + selected.IsOverridden);
            await Tick();
            selected.Value = "b";
            await Tick();
            options.Value = "x,y";
            Console.WriteLine(selected.Value + " " + selected.IsOverridden);
            await Tick();
            selected.Update(v => v + "!");
            selected.Reset();
            Console.WriteLine(selected.Peek());
            await Tick();
            Console.WriteLine(string.Join("|", seen));
            """), """
            a False
            b True
            x False
            x
            a|b|x|x
            """);
    }

    [TestMethod]
    public async Task LinkedStateKeepsAWriteWhenTheSourceResultIsUnchanged()
    {
        await Run(Program("""
            var n = new State<int>(1);
            var parity = new LinkedState<string>(() => n.Value % 2 == 0 ? "even" : "odd");
            parity.Value = "mine";
            n.Value = 3;   // a source it read changed, but its result did not
            Console.WriteLine(parity.Value);
            n.Value = 4;
            Console.WriteLine(parity.Value);
            """), """
            mine
            even
            """);
    }

    [TestMethod]
    public async Task ProjectionRerunsOnlyTheKeysThatChanged()
    {
        await Run(Program("""
            var done = new StateList<bool>(new[] { false, false, false, false });
            var updates = 0;
            var status = new Projection<int, string>(draft =>
            {
                updates++;
                for (var i = 0; i < done.Count; i++) draft[i] = done[i] ? "done" : "open";
            });
            var runs = new int[4];
            for (var i = 0; i < 4; i++) { var id = i; new Watch(() => { runs[id]++; _ = status[id]; }); }
            done[2] = true;
            Console.WriteLine(status[2]);   // fresh before the flush
            await Tick();
            Console.WriteLine(string.Join(",", runs) + " updates " + updates);
            done[0] = true; done[3] = true;
            await Tick();
            Console.WriteLine(string.Join(",", runs) + " " + status[0] + " " + status[1]);
            """), """
            done
            1,1,2,1 updates 2
            2,1,2,2 done open
            """);
    }

    [TestMethod]
    public async Task ProjectionDraftKeepsThePreviousRunAndRemoveNotifies()
    {
        await Run(Program("""
            var selected = new State<int>(1);
            var proj = new Projection<int, bool>(draft =>
            {
                foreach (var k in new List<int>(draft.Keys)) if (draft[k]) draft.Remove(k);
                draft[selected.Value] = true;
            });
            var runs = new int[4];
            for (var i = 0; i < 4; i++) { var id = i; new Watch(() => { runs[id]++; _ = proj[id]; }); }
            selected.Value = 3;
            await Tick();
            Console.WriteLine(string.Join(",", runs) + " " + proj[1] + " " + proj[3] + " keys " + proj.Keys.Count);
            var scope = Scope.Root();
            scope.Run(() => new Watch(() => { _ = proj[9]; }));
            Console.WriteLine("watched " + proj.WatchedKeys);
            scope.Dispose();
            selected.Value = 0;
            await Tick();
            Console.WriteLine("watched " + proj.WatchedKeys);
            """), """
            1,2,1,2 False True keys 1
            watched 5
            watched 4
            """);
    }

    [TestMethod]
    public async Task MapIndexedKeepsOutputsPerPositionAndUpdatesTheItem()
    {
        await Run(Program("""
            var names = new StateList<string>(new[] { "a", "b" });
            var built = 0; var disposed = 0;
            var texts = new List<string>();
            var scope = Scope.Root();
            Computed<IReadOnlyList<string>> mapped = null;
            scope.Run(() => mapped = Signals.MapIndexed<string, string>(() => names, (item, i) =>
            {
                built++;
                Signals.OnCleanup(() => disposed++);
                new Watch(() => texts.Add(i + "=" + item.Value));
                return "row" + i;
            }));
            var outer = 0;
            new Watch(() => { outer++; _ = mapped.Value; });
            names[1] = "B";
            await Tick();
            names.Add("c");
            await Tick();
            names.RemoveAt(0);
            await Tick();
            Console.WriteLine(string.Join(",", mapped.Value) + " built " + built + " disposed " + disposed + " outer " + outer);
            Console.WriteLine(string.Join("|", texts));
            scope.Dispose();
            Console.WriteLine("disposed " + disposed);
            """), """
            row0,row1 built 3 disposed 1 outer 3
            0=a|1=b|1=B|2=c|0=B|1=c
            disposed 3
            """);
    }

    [TestMethod]
    public async Task AReactiveObjectIsFollowedThroughItsStateMembers()
    {
        // A member is reactive by its type. Reading through the chain depends on the holder and on the
        // member of the object it holds now; a plain field is never a dependency.
        await Run(Program("""
            var first = new Card { Id = 1 };
            first.Title.Value = "milk";
            var second = new Card { Id = 2 };
            second.Title.Value = "milk";
            var board = new Board();
            board.Current.Value = first;
            var seen = new List<string>();
            new Watch(() => seen.Add(board.Current.Value.Id + ":" + board.Current.Value.Title.Value));
            first.Title.Value = "bread";      // reruns
            await Tick();
            board.Current.Value = second;     // reruns, although no Title changed
            await Tick();
            first.Title.Value = "eggs";       // the old card: no rerun
            await Tick();
            second.Title.Value = "tea";       // the new card: reruns
            await Tick();
            board.Current.Value.Id = 9;       // a plain field: no rerun
            await Tick();
            Console.WriteLine(string.Join("|", seen));
            """, """
            public class Card
            {
                public int Id;
                public State<string> Title = new State<string>("");
            }
            public class Board
            {
                public State<Card> Current = new State<Card>(null);
            }
            """), """
            1:milk|1:bread|2:milk|2:tea
            """);
    }
}
