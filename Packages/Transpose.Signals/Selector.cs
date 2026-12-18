using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// Answers "is this key the selected one?" so that a change of selection reruns only the two
    /// computations that read the old key and the new key, not every one that asked.
    ///
    /// <para>
    /// A list of 1000 rows that each read <c>selected.Value == row.Id</c> reruns 1000 bindings when the
    /// selection changes. With <c>selector.IsSelected(row.Id)</c> each row depends on its own key only.
    /// </para>
    ///
    /// <para>
    /// <see cref="IsSelected"/> always answers from the current source, also between a write and the
    /// next flush. The per-key notifications go out in the flush, through a <see cref="Watch"/> owned by
    /// the owner current when the selector is created; disposing that owner (or the selector) stops them.
    /// </para>
    /// </summary>
    public sealed class Selector<TKey> : IDisposable
    {
        private readonly Computed<TKey> _source;
        private readonly IEqualityComparer<TKey> _comparer;
        private readonly Dictionary<TKey, State<bool>> _keys;
        private readonly Watch _watch;
        private TKey _selected;
        private bool _hasSelected;

        /// <param name="source">The selected key. What it reads becomes the selector's dependencies.</param>
        /// <param name="comparer">Compares keys. Defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
        /// <param name="name">A name for diagnostics. Defaults to the text of <paramref name="source"/>.</param>
        public Selector(Func<TKey> source, IEqualityComparer<TKey> comparer = null, string name = null,
            [CallerArgumentExpression("source")] string expression = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            _comparer = comparer ?? EqualityComparer<TKey>.Default;
            _keys = new Dictionary<TKey, State<bool>>(_comparer);
            name = name ?? expression;
            // Detached: after the owner is disposed, IsSelected still answers from the source.
            _source = Computed<TKey>.Detached(source, _comparer, name);
            _watch = new Watch(Update, name: "Selector(" + name + ")");
        }

        /// <summary>
        /// Whether <paramref name="key"/> is the selected key. A null key is never tracked per key. Inside a computation this depends on
        /// <paramref name="key"/> only: the computation reruns when the key becomes selected or stops
        /// being selected.
        /// </summary>
        public bool IsSelected(TKey key)
        {
            var current = Signals.Untrack(() => _source.Value);
            if (Runtime.CurrentObserver != null && !_watch.IsDisposed && (object)key != null)
            {
                if (!_keys.TryGetValue(key, out var state))
                {
                    state = new State<bool>(_hasSelected && _comparer.Equals(key, _selected));
                    _keys[key] = state;
                }
                _ = state.Value; // tracked
            }
            return _comparer.Equals(key, current);
        }

        /// <summary>The selected key, tracked like any other read.</summary>
        public TKey Value => _source.Value;

        /// <summary>How many keys are watched right now. For tests and diagnostics.</summary>
        public int WatchedKeys => _keys.Count;

        public void Dispose()
        {
            _watch.Dispose();
            _keys.Clear();
        }

        private void Update()
        {
            var next = _source.Value;
            Signals.Untrack(() =>
            {
                if (_hasSelected && (object)_selected != null && _keys.TryGetValue(_selected, out var previous)) previous.Value = false;
                if ((object)next != null && _keys.TryGetValue(next, out var current)) current.Value = true;
                _selected = next;
                _hasSelected = true;

                // A key nobody reads any more is dropped; IsSelected creates it again on demand.
                List<TKey> unused = null;
                foreach (var pair in _keys)
                    if (pair.Value.ObserverCount == 0) (unused ?? (unused = new List<TKey>())).Add(pair.Key);
                if (unused != null) foreach (var key in unused) _keys.Remove(key);
            });
        }

        public override string ToString() => "Selector(" + (_source.Name ?? "") + ")";
    }
}
