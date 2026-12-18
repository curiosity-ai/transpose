using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// A writable derived value. It follows <c>source</c> like a <see cref="Computed{T}"/>, and it can also
    /// be written like a <see cref="State{T}"/>. A write holds until a value the source reads changes; then
    /// the source's new result replaces it.
    ///
    /// <para>
    /// Use it for a value that starts from other state and that the user can then edit: the selected item
    /// of a list that goes back to the first item when the list changes, a form field that starts from the
    /// record and resets when another record is opened.
    /// </para>
    /// </summary>
    /// <example><code>
    /// var options  = new State&lt;string[]&gt;(new[] { "a", "b" });
    /// var selected = new LinkedState&lt;string&gt;(() => options.Value[0]);
    /// selected.Value = "b";                    // the user's choice
    /// options.Value  = new[] { "x", "y" };     // a new list: selected is "x" again
    /// </code></example>
    public sealed class LinkedState<T> : IReadable<T>
    {
        private readonly Computed<T> _source;
        private readonly Computed<T> _value;
        private readonly State<long> _writes;
        private T _local;
        private bool _hasLocal;
        private long _localSourceVersion;

        /// <summary>A name for diagnostics. Defaults to the text of the source function.</summary>
        public string Name { get; }

        /// <param name="source">Computes the value. What it reads becomes the dependencies; a change of
        /// any of them discards a written value.</param>
        /// <param name="comparer">Decides whether a new value is a change. Equal values notify no one.</param>
        public LinkedState(Func<T> source, IEqualityComparer<T> comparer = null, string name = null,
            [CallerArgumentExpression("source")] string expression = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            Name = name ?? expression;
            _source = new Computed<T>(source, comparer, Name + ".Source");
            _writes = new State<long>(0, name: Name + ".Writes");
            _value = new Computed<T>(Resolve, comparer, Name);
        }

        private T Resolve()
        {
            var fromSource = _source.Value;
            _ = _writes.Value;
            if (_hasLocal && _localSourceVersion == ((ISource)_source).Version) return _local;
            _hasLocal = false;
            _local = default;
            return fromSource;
        }

        /// <summary>The written value while the source has not changed since the write, else the
        /// source's result. Reactive. Setting it is <see cref="Set"/>.</summary>
        public T Value
        {
            get => _value.Value;
            set => Set(value);
        }

        /// <summary>The current value, without becoming a dependency.</summary>
        public T Peek() => _value.Peek();

        /// <summary>Writes <paramref name="value"/>. It holds until the source changes. Answers whether
        /// the visible value changed.</summary>
        public bool Set(T value)
        {
            var before = _value.Peek();
            _source.Peek();
            _local = value;
            _hasLocal = true;
            _localSourceVersion = ((ISource)_source).Version;
            _writes.Value = _writes.Peek() + 1;
            return !EqualityComparer<T>.Default.Equals(before, _value.Peek());
        }

        /// <summary>Writes the result of <paramref name="update"/> applied to the current value, read
        /// without tracking.</summary>
        public bool Update(Func<T, T> update) => Set(update(Peek()));

        /// <summary>Drops a written value, so the value is the source's result again.</summary>
        public void Reset()
        {
            if (!_hasLocal) return;
            _hasLocal = false;
            _local = default;
            _writes.Value = _writes.Peek() + 1;
        }

        /// <summary>Whether a written value is in effect. Not reactive.</summary>
        public bool IsOverridden
        {
            get
            {
                _value.Peek();
                return _hasLocal;
            }
        }

        public override string ToString() => "LinkedState(" + (Name ?? "") + ") = " + Peek();
    }
}
