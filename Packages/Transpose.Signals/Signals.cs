using System;
using System.Collections.Generic;

namespace Transpose.Signals
{
    /// <summary>Entry points of the reactive runtime that are not a node of their own.</summary>
    public static class Signals
    {
        /// <summary>Runs <paramref name="body"/> without recording its reads as dependencies of the
        /// running computation.</summary>
        public static T Untrack<T>(Func<T> body)
        {
            var previous = Runtime.CurrentObserver;
            Runtime.CurrentObserver = null;
            try { return body(); }
            finally { Runtime.CurrentObserver = previous; }
        }

        /// <inheritdoc cref="Untrack{T}"/>
        public static void Untrack(Action body) => Untrack(() => { body(); return true; });

        /// <summary>Runs every watch waiting for the next flush now, instead of at the next microtask.</summary>
        public static void Flush() => Runtime.Flush();

        /// <summary>
        /// Registers <paramref name="cleanup"/> on the current owner: it runs before the owner's next
        /// rerun (for a watch or a computed) and when the owner is disposed. With no owner it is never
        /// run, and a warning says so.
        /// </summary>
        public static void OnCleanup(Action cleanup)
        {
            if (cleanup == null) throw new ArgumentNullException(nameof(cleanup));
            var owner = Runtime.CurrentOwner;
            if (owner == null)
            {
                Runtime.Warn("Transpose.Signals: OnCleanup was called outside any Scope, Watch or Computed; the cleanup will never run.");
                return;
            }
            owner.AddCleanup(cleanup);
        }

        /// <summary>The owner that a node created right now would belong to, or null.</summary>
        public static Owner CurrentOwner => Runtime.CurrentOwner;

        /// <summary>Replaces how a flush is scheduled (default: <c>queueMicrotask</c>). The callback
        /// receives the flush to run. Pass null to restore the default.</summary>
        public static void SetScheduler(Action<Action> scheduler) => Runtime.SetScheduler(scheduler);

        /// <summary>Replaces how an error no <see cref="Scope"/> handled is reported (default:
        /// <c>console.error</c>). Pass null to restore the default.</summary>
        public static void SetUnhandledErrorHandler(Action<Exception> handler) => Runtime.UnhandledError = handler;

        /// <summary>Replaces how a warning is reported (default: <c>console.warn</c>). Pass null to
        /// restore the default.</summary>
        public static void SetWarningHandler(Action<string> handler) => Runtime.Warning = handler;

        /// <summary>Reports a warning through the warning handler. For libraries built on the runtime.</summary>
        public static void Warn(string message) => Runtime.Warn(message);

        /// <summary>
        /// Maps a reactive list to outputs, keeping the output of every item whose key is still there.
        /// <paramref name="map"/> runs once per key, in a <see cref="Scope"/> of its own that is disposed
        /// when the key leaves the list (or the item under it is replaced by a different object), and when
        /// the current owner is disposed. The result is a computed list in the source's order.
        /// </summary>
        /// <exception cref="ArgumentException">Two items in the list have the same key.</exception>
        public static Computed<IReadOnlyList<TOut>> MapKeyed<T, TKey, TOut>(Func<IReadOnlyList<T>> items, Func<T, TKey> key,
            Func<T, TOut> map, string name = null)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (key == null) throw new ArgumentNullException(nameof(key));
            if (map == null) throw new ArgumentNullException(nameof(map));

            var entries = new Dictionary<TKey, MappedItem<T, TOut>>();
            var owner = Runtime.CurrentOwner;
            if (owner != null)
            {
                owner.AddCleanup(() =>
                {
                    foreach (var entry in entries.Values) entry.Scope.Dispose();
                    entries.Clear();
                });
            }

            return new Computed<IReadOnlyList<TOut>>(() =>
            {
                // Enumerated here, tracked, so the mapping reruns when the list changes.
                var list = new List<T>(items());
                return Untrack(() =>
                {
                    var next = new Dictionary<TKey, MappedItem<T, TOut>>();
                    var outputs = new List<TOut>(list.Count);
                    foreach (var item in list)
                    {
                        var k = key(item);
                        if (next.ContainsKey(k))
                            throw new ArgumentException("Transpose.Signals: two items have the key '" + k + "'" + (name != null ? " in " + name : "") + ".");
                        if (entries.TryGetValue(k, out var entry) && EqualityComparer<T>.Default.Equals(entry.Item, item))
                        {
                            entries.Remove(k);
                        }
                        else
                        {
                            var scope = Scope.Root(name != null ? name + "[" + k + "]" : null);
                            var captured = item;
                            entry = new MappedItem<T, TOut>(item, scope.Run(() => map(captured)), scope);
                        }
                        next[k] = entry;
                        outputs.Add(entry.Output);
                    }
                    foreach (var stale in entries.Values) stale.Scope.Dispose();
                    entries.Clear();
                    foreach (var pair in next) entries[pair.Key] = pair.Value;
                    return (IReadOnlyList<TOut>)outputs;
                });
            }, SequenceComparer<TOut>.Instance, name);
        }

        /// <summary>
        /// Maps a reactive list to outputs by position, like SolidJS's <c>mapArray</c> with <c>Index</c>.
        /// <paramref name="map"/> runs once per position, in a <see cref="Scope"/> of its own, and gets the
        /// item at that position as a reactive value: when the item at a position changes, that value
        /// changes and the output stays. Positions past the end of a shorter list are disposed.
        ///
        /// <para>
        /// Use it where items have no identity of their own (strings, numbers, values that are replaced
        /// rather than edited) and the output is costly to build: a list of text inputs keeps its inputs,
        /// and their focus, when a value changes. Where items have keys, <see cref="MapKeyed"/> keeps each
        /// output with its item instead.
        /// </para>
        /// <para>The result is a computed list that changes only when the length changes.</para>
        /// </summary>
        public static Computed<IReadOnlyList<TOut>> MapIndexed<T, TOut>(Func<IReadOnlyList<T>> items,
            Func<IReadable<T>, int, TOut> map, IEqualityComparer<T> comparer = null, string name = null)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (map == null) throw new ArgumentNullException(nameof(map));

            var slots = new List<IndexedItem<T, TOut>>();
            var owner = Runtime.CurrentOwner;
            if (owner != null)
            {
                owner.AddCleanup(() =>
                {
                    foreach (var slot in slots) slot.Scope.Dispose();
                    slots.Clear();
                });
            }

            return new Computed<IReadOnlyList<TOut>>(() =>
            {
                var list = new List<T>(items());
                return Untrack(() =>
                {
                    var common = Math.Min(list.Count, slots.Count);
                    for (var i = 0; i < common; i++) slots[i].Item.Value = list[i];
                    for (var i = slots.Count - 1; i >= list.Count; i--)
                    {
                        slots[i].Scope.Dispose();
                        slots.RemoveAt(i);
                    }
                    for (var i = slots.Count; i < list.Count; i++)
                    {
                        var index = i;
                        var scope = Scope.Root(name != null ? name + "[" + i + "]" : null);
                        var item = new State<T>(list[i], comparer, name: (name ?? "MapIndexed") + "[" + i + "]");
                        slots.Add(new IndexedItem<T, TOut>(item, scope.Run(() => map(item, index)), scope));
                    }
                    var outputs = new List<TOut>(slots.Count);
                    foreach (var slot in slots) outputs.Add(slot.Output);
                    return (IReadOnlyList<TOut>)outputs;
                });
            }, SequenceComparer<TOut>.Instance, name);
        }

        private sealed class IndexedItem<T, TOut>
        {
            public readonly State<T> Item;
            public readonly TOut Output;
            public readonly Scope Scope;

            public IndexedItem(State<T> item, TOut output, Scope scope)
            {
                Item = item;
                Output = output;
                Scope = scope;
            }
        }

        private sealed class MappedItem<T, TOut>
        {
            public readonly T Item;
            public readonly TOut Output;
            public readonly Scope Scope;

            public MappedItem(T item, TOut output, Scope scope)
            {
                Item = item;
                Output = output;
                Scope = scope;
            }
        }

        private sealed class SequenceComparer<TOut> : IEqualityComparer<IReadOnlyList<TOut>>
        {
            public static readonly SequenceComparer<TOut> Instance = new SequenceComparer<TOut>();

            public bool Equals(IReadOnlyList<TOut> x, IReadOnlyList<TOut> y)
            {
                if (ReferenceEquals(x, y)) return true;
                if (x == null || y == null || x.Count != y.Count) return false;
                var comparer = EqualityComparer<TOut>.Default;
                for (var i = 0; i < x.Count; i++)
                    if (!comparer.Equals(x[i], y[i])) return false;
                return true;
            }

            public int GetHashCode(IReadOnlyList<TOut> obj) => obj == null ? 0 : obj.Count;
        }
    }
}
