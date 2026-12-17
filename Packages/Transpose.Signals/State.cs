using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// A value that reactive computations depend on by reading it. A write is visible to the next read
    /// at once; the <see cref="Watch"/>es that read it rerun together at the next flush. Writing a value
    /// equal to the current one (by the comparer, <see cref="EqualityComparer{T}.Default"/> unless one is
    /// given) changes nothing and notifies no one.
    /// </summary>
    public sealed class State<T> : ISource, IReadable<T>
    {
        private T _value;
        private long _version;
        private readonly List<Observer> _observers = new List<Observer>();
        private readonly IEqualityComparer<T> _comparer;

        /// <summary>A name for diagnostics. Defaults to the member and line that created the state.</summary>
        public string Name { get; }

        public State(T initial = default, IEqualityComparer<T> comparer = null, string name = null,
            [CallerMemberName] string member = null, [CallerLineNumber] int line = 0)
        {
            _value = initial;
            _comparer = comparer ?? EqualityComparer<T>.Default;
            Name = name ?? (member != null ? member + ":" + line : null);
        }

        /// <summary>The current value. Reading it inside a <see cref="Computed{T}"/> or a
        /// <see cref="Watch"/> makes that computation depend on this state.</summary>
        public T Value
        {
            get
            {
                Runtime.CurrentObserver?.Track(this);
                return _value;
            }
            set => Set(value);
        }

        /// <summary>The current value, without becoming a dependency of the running computation.</summary>
        public T Peek() => _value;

        /// <summary>Writes <paramref name="value"/>. Answers whether the value changed.</summary>
        public bool Set(T value)
        {
            if (_comparer.Equals(_value, value)) return false;
            _value = value;
            _version++;
            Runtime.GlobalVersion++;
            for (var i = 0; i < _observers.Count; i++) _observers[i].Notify();
            return true;
        }

        /// <summary>Writes the result of <paramref name="update"/> applied to the current value, which
        /// is read without tracking.</summary>
        public bool Update(Func<T, T> update) => Set(update(_value));

        /// <summary>How many computations are subscribed to this state right now.</summary>
        public int ObserverCount => _observers.Count;

        long ISource.Version => _version;

        void ISource.Refresh() { }

        void ISource.AddObserver(Observer observer) => _observers.Add(observer);

        void ISource.RemoveObserver(Observer observer) => _observers.Remove(observer);

        public override string ToString() => "State(" + (Name ?? "") + ") = " + _value;
    }
}
