using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Transpose.Signals
{
    /// <summary>
    /// A value that is loaded asynchronously, and loaded again whenever a value the loader read before
    /// its first <c>await</c> changes. While it reloads it keeps the last value, so a screen does not fall
    /// back to a placeholder on every refresh; <see cref="IsLoading"/> says that a load is running.
    ///
    /// <para>
    /// A new load cancels the previous one (its token is cancelled and its result ignored), so the value
    /// never goes back to an older answer. Reading <see cref="Value"/> before the first load has finished
    /// registers this state with the nearest scope that tracks pending loads (a loading boundary); reading
    /// it after a load failed throws the error, which goes to the nearest scope with an error handler.
    /// </para>
    /// </summary>
    public sealed class AsyncState<T> : Owner, IReadable<T>
    {
        private readonly Func<CancellationToken, Task<T>> _load;
        private readonly State<T> _value;
        private readonly State<bool> _loading;
        private readonly State<bool> _hasValue;
        private readonly State<Exception> _error;
        private readonly State<int> _refetch;
        private readonly List<Scope> _boundaries = new List<Scope>();
        private CancellationTokenSource _cancel;
        private long _run;

        /// <param name="load">Loads the value. What it reads before its first <c>await</c> is tracked.</param>
        /// <param name="initial">The value until the first load finishes.</param>
        public AsyncState(Func<Task<T>> load, T initial = default, string name = null,
            [CallerArgumentExpression("load")] string expression = null)
            : this(WithoutToken(load), initial, name ?? expression) { }

        /// <param name="load">Loads the value. The token is cancelled when a newer load starts or the
        /// state is disposed. What it reads before its first <c>await</c> is tracked.</param>
        /// <param name="initial">The value until the first load finishes.</param>
        public AsyncState(Func<CancellationToken, Task<T>> load, T initial = default, string name = null,
            [CallerArgumentExpression("load")] string expression = null)
            : this(load, initial, name ?? expression, 0) { }

        private AsyncState(Func<CancellationToken, Task<T>> load, T initial, string name, int _) : base(attach: true)
        {
            _load = load ?? throw new ArgumentNullException(nameof(load));
            Name = name;
            _value = new State<T>(initial, name: name + ".Value");
            _loading = new State<bool>(false, name: name + ".IsLoading");
            _hasValue = new State<bool>(false, name: name + ".HasValue");
            _error = new State<Exception>(null, name: name + ".Error");
            _refetch = new State<int>(0, name: name + ".Refetch");
            RunAsOwner(() => new Watch(Start, name + ".Load"));
        }

        private static Func<CancellationToken, Task<T>> WithoutToken(Func<Task<T>> load)
        {
            if (load == null) throw new ArgumentNullException(nameof(load));
            return _ => load();
        }

        /// <summary>
        /// The last loaded value (or the initial value before the first load). Reactive. Throws the error
        /// of the last load if it failed.
        /// </summary>
        public T Value
        {
            get
            {
                if (_error.Value is Exception error) throw error;
                if (!_hasValue.Value && _loading.Peek()) RegisterPending();
                return _value.Value;
            }
        }

        /// <summary>The value without tracking, and without throwing for a failed load.</summary>
        public T Peek() => _value.Peek();

        /// <summary>Whether a load is running. Reactive.</summary>
        public bool IsLoading => _loading.Value;

        /// <summary>Whether a load has finished successfully at least once (or <see cref="Set"/> was
        /// called). Reactive.</summary>
        public bool HasValue => _hasValue.Value;

        /// <summary>The error of the last load, or null. Reactive.</summary>
        public Exception Error => _error.Value;

        /// <summary>Loads again, at the next flush, even though nothing it read has changed.</summary>
        public void Refetch() => _refetch.Value = _refetch.Peek() + 1;

        /// <summary>Replaces the value locally (an optimistic update) and cancels a running load.</summary>
        public void Set(T value)
        {
            CancelRunning();
            Complete(value);
        }

        private void Start()
        {
            var _ = _refetch.Value;
            CancelRunning();
            var run = _run;
            _cancel = new CancellationTokenSource();
            Task<T> task;
            try
            {
                task = _load(_cancel.Token);
            }
            catch (Exception ex)
            {
                Fail(ex);
                return;
            }
            _loading.Value = true;
            Signals.Untrack(() => Await(task, run));
        }

        private async void Await(Task<T> task, long run)
        {
            T value;
            try
            {
                value = await task;
            }
            catch (Exception ex)
            {
                if (run == _run && !IsDisposed) Fail(ex);
                return;
            }
            if (run == _run && !IsDisposed) Complete(value);
        }

        private void CancelRunning()
        {
            _run++;
            if (_cancel != null)
            {
                var cancel = _cancel;
                _cancel = null;
                cancel.Cancel();
            }
        }

        private void Complete(T value)
        {
            _value.Value = value;
            _hasValue.Value = true;
            _error.Value = null;
            _loading.Value = false;
            ReleasePending();
        }

        private void Fail(Exception ex)
        {
            _error.Value = ex;
            _loading.Value = false;
            ReleasePending();
        }

        private void RegisterPending()
        {
            var boundary = Runtime.CurrentOwner?.FindPendingBoundary();
            if (boundary == null || _boundaries.Contains(boundary)) return;
            _boundaries.Add(boundary);
            boundary.AddPending(this);
        }

        private void ReleasePending()
        {
            if (_boundaries.Count == 0) return;
            var boundaries = _boundaries.ToArray();
            _boundaries.Clear();
            foreach (var boundary in boundaries) boundary.RemovePending(this);
        }

        protected override void OnDisposed()
        {
            CancelRunning();
            ReleasePending();
        }

        public override string ToString() => "AsyncState(" + (Name ?? "") + ")";
    }
}
