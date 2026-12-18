using System;
using System.Collections;
using System.Collections.Generic;

namespace Transpose.Signals
{
    /// <summary>
    /// A list whose reads are tracked: a computation that reads its count, an item or enumerates it
    /// reruns when the list changes. Every change notifies once; render it with a keyed mapping
    /// (<see cref="Signals.MapKeyed"/>, or a UI toolkit's ForEach) to touch only the rows that changed.
    /// </summary>
    public sealed class StateList<T> : IReadOnlyList<T>
    {
        private readonly List<T> _items;
        private readonly State<long> _version;

        public StateList(IEnumerable<T> items = null, string name = null)
        {
            _items = items == null ? new List<T>() : new List<T>(items);
            Name = name;
            _version = new State<long>(0, name: (name ?? "StateList") + ".Version");
        }

        /// <summary>A name for diagnostics.</summary>
        public string Name { get; }

        private void Track() { var _ = _version.Value; }

        private void Changed() => _version.Value = _version.Peek() + 1;

        public int Count { get { Track(); return _items.Count; } }

        public T this[int index]
        {
            get { Track(); return _items[index]; }
            set { _items[index] = value; Changed(); }
        }

        /// <summary>The items, without tracking. The list is live: do not keep it across a change.</summary>
        public IReadOnlyList<T> Peek() => _items;

        public void Add(T item) { _items.Add(item); Changed(); }

        public void AddRange(IEnumerable<T> items) { _items.AddRange(items); Changed(); }

        public void Insert(int index, T item) { _items.Insert(index, item); Changed(); }

        public bool Remove(T item)
        {
            if (!_items.Remove(item)) return false;
            Changed();
            return true;
        }

        public void RemoveAt(int index) { _items.RemoveAt(index); Changed(); }

        public int RemoveAll(Predicate<T> match)
        {
            var removed = _items.RemoveAll(match);
            if (removed > 0) Changed();
            return removed;
        }

        public void Clear()
        {
            if (_items.Count == 0) return;
            _items.Clear();
            Changed();
        }

        /// <summary>Moves the item at <paramref name="from"/> so that it ends up at <paramref name="to"/>.</summary>
        public void Move(int from, int to)
        {
            if (from == to) return;
            var item = _items[from];
            _items.RemoveAt(from);
            _items.Insert(to, item);
            Changed();
        }

        /// <summary>Replaces every item in one change.</summary>
        public void ReplaceAll(IEnumerable<T> items)
        {
            var next = new List<T>(items);
            _items.Clear();
            _items.AddRange(next);
            Changed();
        }

        public void Sort(Comparison<T> comparison) { _items.Sort(comparison); Changed(); }

        public int IndexOf(T item) { Track(); return _items.IndexOf(item); }

        public bool Contains(T item) { Track(); return _items.Contains(item); }

        public T[] ToArray() { Track(); return _items.ToArray(); }

        /// <summary>Enumerates a snapshot, so the list can change while it is being enumerated.</summary>
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)ToArray()).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
