# Transpose.Signals

Fine-grained reactive state for [Transpose](https://github.com/curiosity-ai/transpose), the C# to
JavaScript compiler. No DOM dependency: a UI toolkit (Tesserae) binds its components to it.

```csharp
using Transpose.Signals;

var first = new State<string>("Ada");
var last  = new State<string>("Lovelace");
var full  = new Computed<string>(() => first.Value + " " + last.Value);

new Watch(() => Console.WriteLine(full.Value));   // prints "Ada Lovelace" now

first.Value = "Augusta";
last.Value  = "King";
// one flush, at the next microtask: prints "Augusta King" once
```

## The model

| Type | What it is |
| --- | --- |
| `State<T>` | A value. Reading `.Value` inside a computation makes it a dependency. A write is readable at once. |
| `Computed<T>` | A derived value. Lazy, cached, recomputed only when a source changed. Never stale. |
| `Watch` | A side effect. Runs now, then once per flush after a source changed. |
| `Scope` | A lifetime. Everything created inside `scope.Run(...)` is disposed with it. Catches errors (`OnError`) and counts first loads (`TrackPending`). |
| `AsyncState<T>` | A value loaded by a `Task`. Reloads when what the loader read changes, keeps the last value while it reloads, cancels stale loads. `.IsLoading`, `.Error`, `.Value`. |
| `StateList<T>` | A list whose reads are tracked. One notification per change. |
| `LinkedState<T>` | A writable derived value: follows its source like a `Computed<T>`, can be written like a `State<T>`, and a write holds until the source changes. |
| `Selector<TKey>` | `IsSelected(key)` depends on that key only, so a change of selection reruns two rows, not all of them. |
| `Signals.MapKeyed` | Maps a list by key. An item's output and its scope live as long as its key. |
| `Projection<TKey, TValue>` | A keyed map derived by changing it in place. `projection[key]` depends on that key only. `Selector` is the one-key-true case. |
| `Signals.MapIndexed` | Maps a list by position. A position's output stays; its item is a reactive value that changes in place. |
| `IReadable<T>` | What `State<T>`, `Computed<T>` and `AsyncState<T>` have in common (`.Value`, `.Peek()`), for a library that takes any of them. |

Rules:

- **Tracking is automatic on read.** `Signals.Untrack(() => ...)` reads without depending.
- **Watches are batched.** Writes mark watches; one flush runs them, in creation order, as a
  microtask (`Signals.SetScheduler` replaces that, `Signals.Flush()` runs it now).
- **Equal writes are no-ops.** A write equal to the current value (by the comparer) notifies no one,
  and a computed whose result did not change stops the propagation.
- **Owners dispose what they own.** A watch disposes what its previous run created before it reruns.
  `Signals.OnCleanup(...)` registers a callback on the current owner.
- **Errors go to the nearest scope with a handler**, else to `Signals.SetUnhandledErrorHandler`
  (default: `console.error`). A computed keeps its exception and throws it on every read.
- **A watch that keeps changing what it reads is stopped** after 100 runs in one flush (or 100,000
  runs of all watches), and the cycle is reported as its error. It runs again when a value it reads
  changes.
- **An unobserved computed holds nothing.** It unsubscribes from its sources when its last observer
  goes away, and checks versions on the next read instead.

## Reactive objects

There is no generator and no attribute. A class says which members are reactive by their type: a
`State<T>` or a `StateList<T>` member is reactive, every other member is a plain value.

```csharp
class Board
{
    public int           Id;                    // plain: nothing depends on it
    public State<Card>   Current = new(null);
}
class Card
{
    public State<string> Title = new("");
}

new Watch(() => Console.WriteLine(board.Current.Value.Title.Value));
```

The watch depends on `Current` and on the `Title` of the card it holds. A new title reruns it, and so
does a new card, even when the old card's `Title` did not change; from then on it depends on the new
card's `Title`. Read through the chain inside the function: a binding handed `card.Title` itself stays
on that card.

`Transpose.Newtonsoft.Json` and `Transpose.System.Text.Json` read a `State<T>` member from a plain
`T` and a `StateList<T>` member from an array, and write them the same way, so such a class reads
straight from a server response. A `State` a member already holds is kept and given the new value.

## Requirements

A `tps` that passes caller-information arguments. Nodes are named after their call site (`State<T>`
after the member and line, `Computed<T>` and `Watch` after the text of their lambda); an older compiler
leaves those names empty.
