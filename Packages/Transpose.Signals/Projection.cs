using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// A keyed map that is derived from other state by changing it in place, like SolidJS's
    /// <c>createProjection</c>. The update function receives the map (a <see cref="ProjectionDraft{TKey, TValue}"/>)
    /// with the values of its previous run and sets only the keys that change. A computation that reads
    /// <c>projection[key]</c> depends on that key only, so it reruns only when that key is set to a new value.
    ///
    /// <para>
    /// <see cref="Selector{TKey}"/> is the common special case: one key true, every other key false. A
    /// projection does the same for any value: a status per row, a count per group, the rows that match
    /// a filter.
    /// </para>
    /// <para>
    /// The update runs when the projection is created and again when a value it read changes. Reading
    /// the projection between a write and the next flush runs the pending update first, so a read never
    /// sees a stale value. The update belongs to the owner current at creation; disposing that owner (or
    /// the projection) stops it.
    /// </para>
    /// </summary>
    /// <example><code>
    /// // Each row reruns only when its own status changes.
    /// var status = new Projection&lt;int, string&gt;(draft =>
    /// {
    ///     foreach (var job in jobs.Value) draft[job.Id] = job.Done ? "done" : "running";
    /// });
    /// row.Bind(() => status[id], (r, s) => r.Text(s));
    /// </code></example>
    public sealed class Projection<TKey, TValue> : IDisposable
    {
        private readonly Dictionary<TKey, TValue> _values;
        private readonly Dictionary<TKey, State<TValue>> _keys;
        private readonly IEqualityComparer<TValue> _valueComparer;
        private readonly Watch _watch;
        private readonly ProjectionDraft<TKey, TValue> _draft;

        /// <summary>A name for diagnostics. Defaults to the text of the update function.</summary>
        public string Name { get; }

        /// <param name="update">Sets the values that change. What it reads becomes the dependencies.</param>
        /// <param name="keyComparer">Compares keys. Defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
        /// <param name="valueComparer">Decides whether a new value for a key is a change.</param>
        public Projection(Action<ProjectionDraft<TKey, TValue>> update, IEqualityComparer<TKey> keyComparer = null,
            IEqualityComparer<TValue> valueComparer = null, string name = null,
            [CallerArgumentExpression("update")] string expression = null)
        {
            if (update == null) throw new ArgumentNullException(nameof(update));
            keyComparer = keyComparer ?? EqualityComparer<TKey>.Default;
            _valueComparer = valueComparer ?? EqualityComparer<TValue>.Default;
            _values = new Dictionary<TKey, TValue>(keyComparer);
            _keys = new Dictionary<TKey, State<TValue>>(keyComparer);
            _draft = new ProjectionDraft<TKey, TValue>(this);
            Name = name ?? expression;
            _watch = new Watch(() =>
            {
                update(_draft);
                Signals.Untrack(DropUnread);
            }, name: "Projection(" + Name + ")");
        }

        /// <summary>The value of <paramref name="key"/>, or the default when no run set it. Inside a
        /// computation this depends on <paramref name="key"/> only.</summary>
        public TValue this[TKey key]
        {
            get
            {
                Refresh();
                var current = _values.TryGetValue(key, out var value) ? value : default;
                if (Runtime.CurrentObserver != null && !_watch.IsDisposed && (object)key != null)
                {
                    if (!_keys.TryGetValue(key, out var state))
                    {
                        state = new State<TValue>(current, _valueComparer, Name + "[" + key + "]");
                        _keys[key] = state;
                    }
                    _ = state.Value; // tracked
                }
                return current;
            }
        }

        /// <summary>Whether a run set <paramref name="key"/> and did not remove it. Not reactive: read
        /// the value with the indexer to depend on it.</summary>
        public bool ContainsKey(TKey key)
        {
            Refresh();
            return _values.ContainsKey(key);
        }

        /// <summary>The keys that are set now, without tracking.</summary>
        public IReadOnlyCollection<TKey> Keys
        {
            get
            {
                Refresh();
                return _values.Keys;
            }
        }

        /// <summary>How many keys are read by a computation right now. For tests and diagnostics.</summary>
        public int WatchedKeys => _keys.Count;

        public void Dispose()
        {
            _watch.Dispose();
            _keys.Clear();
        }

        private void Refresh()
        {
            if (!_watch.IsDisposed) _watch.RunIfStale();
        }

        internal TValue Get(TKey key) => _values.TryGetValue(key, out var value) ? value : default;

        internal bool Has(TKey key) => _values.ContainsKey(key);

        internal void Set(TKey key, TValue value)
        {
            _values[key] = value;
            if (_keys.TryGetValue(key, out var state)) Signals.Untrack(() => state.Value = value);
        }

        internal void Remove(TKey key)
        {
            if (!_values.Remove(key)) return;
            if (_keys.TryGetValue(key, out var state)) Signals.Untrack(() => state.Value = default);
        }

        internal void Clear()
        {
            foreach (var key in new List<TKey>(_values.Keys)) Remove(key);
        }

        internal IReadOnlyCollection<TKey> CurrentKeys => _values.Keys;

        private void DropUnread()
        {
            // A key nobody reads any more is dropped; the indexer creates it again on demand.
            List<TKey> unused = null;
            foreach (var pair in _keys)
                if (pair.Value.ObserverCount == 0) (unused ?? (unused = new List<TKey>())).Add(pair.Key);
            if (unused != null) foreach (var key in unused) _keys.Remove(key);
        }

        public override string ToString() => "Projection(" + (Name ?? "") + ")";
    }

    /// <summary>
    /// The map a <see cref="Projection{TKey, TValue}"/>'s update changes. It holds the values of the
    /// previous run. Reads here are not tracked: they are the update's own state, not a dependency.
    /// </summary>
    public sealed class ProjectionDraft<TKey, TValue>
    {
        private readonly Projection<TKey, TValue> _owner;

        internal ProjectionDraft(Projection<TKey, TValue> owner) { _owner = owner; }

        /// <summary>The value from the previous run (or set earlier in this run), or the default. Setting
        /// it notifies the computations that read this key, if the value changed.</summary>
        public TValue this[TKey key]
        {
            get => _owner.Get(key);
            set => _owner.Set(key, value);
        }

        /// <summary>Whether <paramref name="key"/> has a value.</summary>
        public bool ContainsKey(TKey key) => _owner.Has(key);

        /// <summary>Removes <paramref name="key"/>. A computation that reads it then sees the default.</summary>
        public void Remove(TKey key) => _owner.Remove(key);

        /// <summary>Removes every key.</summary>
        public void Clear() => _owner.Clear();

        /// <summary>The keys that have a value.</summary>
        public IReadOnlyCollection<TKey> Keys => _owner.CurrentKeys;
    }
}
