using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// A value derived from other reactive values. It is computed the first time it is read and again
    /// only when a source it read last time has changed, so a read straight after a write never sees a
    /// stale value and a derived value nobody reads costs nothing.
    ///
    /// <para>
    /// While something observes it, it is subscribed to its sources. When the last observer goes away it
    /// unsubscribes, so an unobserved computed holds no reference from its sources and can be collected;
    /// a read then checks its sources' versions instead.
    /// </para>
    /// <para>
    /// An exception thrown by the function is kept and thrown again by every read until a source
    /// changes. The function runs as the owner of what it creates, which is disposed before each rerun.
    /// </para>
    /// </summary>
    public sealed class Computed<T> : Observer, ISource, IReadable<T>
    {
        private readonly Func<T> _fn;
        private readonly IEqualityComparer<T> _comparer;
        private readonly List<Observer> _observers = new List<Observer>();
        private T _value;
        private Exception _error;
        private long _version;
        private bool _hasRun;
        private bool _stale;
        private bool _computing;
        private long _seenGlobalVersion = -1;

        /// <param name="fn">Computes the value. What it reads becomes its sources.</param>
        /// <param name="comparer">Decides whether a new result is a change. A result equal to the
        /// previous one does not notify observers.</param>
        /// <param name="name">A name for diagnostics. Defaults to the text of <paramref name="fn"/>.</param>
        public Computed(Func<T> fn, IEqualityComparer<T> comparer = null, string name = null,
            [CallerArgumentExpression("fn")] string expression = null)
            : this(fn, comparer, name ?? expression, attach: true) { }

        private Computed(Func<T> fn, IEqualityComparer<T> comparer, string name, bool attach) : base(attach)
        {
            _fn = fn ?? throw new ArgumentNullException(nameof(fn));
            _comparer = comparer ?? EqualityComparer<T>.Default;
            Name = name;
        }

        /// <summary>
        /// A computed that belongs to no owner. It is never disposed by a scope; it releases its sources
        /// whenever nothing observes it, so it does not leak. Use it for a computed that can first be read
        /// from anywhere, such as one held by a long-lived object (<see cref="Selector{TKey}"/> does).
        /// </summary>
        public static Computed<T> Detached(Func<T> fn, IEqualityComparer<T> comparer = null, string name = null,
            [CallerArgumentExpression("fn")] string expression = null)
            => new Computed<T>(fn, comparer, name ?? expression, attach: false);

        /// <summary>The current value, computed if needed. Reading it inside another computation makes
        /// that computation depend on this one. Throws what the function threw.</summary>
        public T Value
        {
            get
            {
                Refresh();
                var observer = Runtime.CurrentObserver;
                if (observer != null && observer != this) observer.Track(this);
                if (_error != null) throw _error;
                return _value;
            }
        }

        /// <summary>The current value, computed if needed, without becoming a dependency.</summary>
        public T Peek()
        {
            Refresh();
            if (_error != null) throw _error;
            return _value;
        }

        /// <summary>How many computations are subscribed to this one right now.</summary>
        public int ObserverCount => _observers.Count;

        long ISource.Version => _version;

        void ISource.Refresh() => Refresh();

        private void Refresh()
        {
            if (IsDisposed) return;
            if (_computing)
                throw new InvalidOperationException("Transpose.Signals: '" + Name + "' reads itself while it computes.");
            if (_hasRun)
            {
                if (Subscribed) { if (!_stale) return; }
                else if (_seenGlobalVersion == Runtime.GlobalVersion) return;
            }
            if (!_hasRun || SourcesChanged()) Recompute();
            _stale = false;
            _seenGlobalVersion = Runtime.GlobalVersion;
        }

        private void Recompute()
        {
            ResetChildren();
            T next = default;
            Exception error = null;
            _computing = true;
            try
            {
                next = RunTracked(_fn);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                _computing = false;
            }
            var changed = !_hasRun || error != null || _error != null || !_comparer.Equals(_value, next);
            _hasRun = true;
            if (!changed) return;
            if (error == null) _value = next;
            _error = error;
            _version++;
        }

        internal override void Notify()
        {
            if (_stale) return;
            _stale = true;
            for (var i = 0; i < _observers.Count; i++) _observers[i].Notify();
        }

        void ISource.AddObserver(Observer observer)
        {
            if (_observers.Count == 0 && !IsDisposed)
            {
                Refresh();
                SubscribeToSources();
                _stale = false;
            }
            _observers.Add(observer);
        }

        void ISource.RemoveObserver(Observer observer)
        {
            _observers.Remove(observer);
            if (_observers.Count == 0)
            {
                UnsubscribeFromSources();
                _seenGlobalVersion = -1;
            }
        }

        public override string ToString() => "Computed(" + (Name ?? "") + ")";
    }
}
