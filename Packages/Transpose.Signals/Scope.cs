using System;
using System.Collections.Generic;

namespace Transpose.Signals
{
    /// <summary>
    /// An owner with no computation of its own: the lifetime of a part of the application (a screen, a
    /// list row, a component). Everything created inside <see cref="Run{T}"/> belongs to it and is
    /// disposed with it. A scope can also catch the errors of what it owns (<see cref="OnError"/>) and
    /// collect the first loads of the <see cref="AsyncState{T}"/>s read inside it
    /// (<see cref="TrackPending"/>), which is what a loading or error boundary is built on.
    /// </summary>
    public sealed class Scope : Owner
    {
        private Action<Exception> _onError;
        private List<object> _pending;
        private State<int> _pendingCount;

        /// <summary>A scope that belongs to the current owner, if there is one.</summary>
        public Scope(string name = null) : base(attach: true) { Name = name; }

        private Scope(string name, bool attach) : base(attach) { Name = name; }

        /// <summary>A scope that belongs to no owner: it lives until it is disposed.</summary>
        public static Scope Root(string name = null) => new Scope(name, attach: false);

        /// <summary>Runs <paramref name="body"/> with this scope as the owner. Reads inside it are not
        /// dependencies of any computation that called it.</summary>
        public T Run<T>(Func<T> body)
        {
            if (IsDisposed) throw new ObjectDisposedException("Scope " + Name);
            return RunAsOwner(body);
        }

        /// <inheritdoc cref="Run{T}"/>
        public void Run(Action body) => Run(() => { body(); return true; });

        /// <summary>Handles the exceptions of the watches and cleanups this scope owns. An exception
        /// thrown by <paramref name="handler"/> goes to the next scope up.</summary>
        public Scope OnError(Action<Exception> handler)
        {
            _onError = handler;
            return this;
        }

        internal bool TryHandle(Exception ex)
        {
            if (_onError == null || IsDisposed) return false;
            try
            {
                _onError(ex);
            }
            catch (Exception inner)
            {
                if (Parent != null) Parent.HandleError(inner);
                else Runtime.ReportUnhandled(inner);
            }
            return true;
        }

        /// <summary>
        /// Makes this scope count the <see cref="AsyncState{T}"/>s read inside it that are loading for the
        /// first time. <see cref="IsPending"/> is true while there is at least one.
        /// </summary>
        public Scope TrackPending()
        {
            if (_pending == null)
            {
                _pending = new List<object>();
                _pendingCount = new State<int>(0, name: (Name ?? "Scope") + ".Pending");
            }
            return this;
        }

        internal bool TracksPending => _pending != null;

        /// <summary>Whether a first load read inside this scope is still running. Reactive. Always false
        /// unless <see cref="TrackPending"/> was called.</summary>
        public bool IsPending => _pendingCount != null && _pendingCount.Value > 0;

        internal void AddPending(object source)
        {
            if (_pending == null || IsDisposed || _pending.Contains(source)) return;
            _pending.Add(source);
            _pendingCount.Value = _pending.Count;
        }

        internal void RemovePending(object source)
        {
            if (_pending == null || !_pending.Remove(source)) return;
            _pendingCount.Value = _pending.Count;
        }

        public override string ToString() => "Scope(" + (Name ?? "") + ")";
    }
}
