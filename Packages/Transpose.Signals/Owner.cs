using System;
using System.Collections.Generic;

namespace Transpose.Signals
{
    /// <summary>
    /// Something that other reactive nodes can belong to. A <see cref="Watch"/>, a
    /// <see cref="Computed{T}"/>, an <see cref="AsyncState{T}"/> or a <see cref="Scope"/> created while
    /// an owner is current becomes its child, and disposing the owner disposes its children and runs its
    /// cleanups (<see cref="Signals.OnCleanup"/>), newest first. A watch is also the owner of what it
    /// creates while it runs, so a rerun first disposes what the previous run made.
    /// </summary>
    public abstract class Owner : IDisposable
    {
        internal Owner Parent;
        private List<Owner> _children;
        private List<Action> _cleanups;

        /// <summary>A name for diagnostics.</summary>
        public string Name { get; protected set; }

        /// <summary>Creation order, which is also the order a flush runs watches in.</summary>
        internal readonly long Id = Runtime.NextId();

        public bool IsDisposed { get; private set; }

        /// <param name="attach">Whether the node belongs to the current owner. False makes a root.</param>
        protected Owner(bool attach)
        {
            if (attach && Runtime.CurrentOwner != null && !Runtime.CurrentOwner.IsDisposed)
            {
                Parent = Runtime.CurrentOwner;
                Parent.AddChild(this);
            }
        }

        private void AddChild(Owner child) => (_children ?? (_children = new List<Owner>())).Add(child);

        private void RemoveChild(Owner child) => _children?.Remove(child);

        internal void AddCleanup(Action cleanup)
        {
            if (IsDisposed)
            {
                // Registered after the end of the owner's life: there is no later moment to run it in.
                cleanup();
                return;
            }
            (_cleanups ?? (_cleanups = new List<Action>())).Add(cleanup);
        }

        /// <summary>Disposes what this owner made and runs its cleanups, keeping the owner itself alive
        /// (the start of a watch's rerun).</summary>
        internal void ResetChildren()
        {
            if (_children != null && _children.Count > 0)
            {
                var children = _children.ToArray();
                _children.Clear();
                for (var i = children.Length - 1; i >= 0; i--)
                {
                    children[i].Parent = null;
                    children[i].Dispose();
                }
            }
            if (_cleanups != null && _cleanups.Count > 0)
            {
                var cleanups = _cleanups.ToArray();
                _cleanups.Clear();
                for (var i = cleanups.Length - 1; i >= 0; i--)
                {
                    try { cleanups[i](); }
                    catch (Exception ex) { HandleError(ex); }
                }
            }
        }

        /// <summary>Disposes this owner, everything it owns, and runs its cleanups. Idempotent.</summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            ResetChildren();
            IsDisposed = true;
            OnDisposed();
            if (Parent != null)
            {
                Parent.RemoveChild(this);
                Parent = null;
            }
        }

        /// <summary>Releases what the subclass holds (its subscriptions to sources).</summary>
        protected virtual void OnDisposed() { }

        /// <summary>
        /// Hands <paramref name="ex"/> to the nearest <see cref="Scope"/> above this owner that has an
        /// error handler, or reports it as unhandled.
        /// </summary>
        internal void HandleError(Exception ex)
        {
            for (var o = this; o != null; o = o.Parent)
            {
                if (o is Scope scope && scope.TryHandle(ex)) return;
            }
            Runtime.ReportUnhandled(ex);
        }

        /// <summary>The nearest scope at or above this owner that collects pending async reads.</summary>
        internal Scope FindPendingBoundary()
        {
            for (var o = this; o != null; o = o.Parent)
                if (o is Scope scope && scope.TracksPending) return scope;
            return null;
        }

        /// <summary>Runs <paramref name="body"/> with this as the current owner and no observer, so what
        /// it creates belongs here and what it reads is not a dependency of whatever called it.</summary>
        internal T RunAsOwner<T>(Func<T> body)
        {
            var previousOwner = Runtime.CurrentOwner;
            var previousObserver = Runtime.CurrentObserver;
            Runtime.CurrentOwner = this;
            Runtime.CurrentObserver = null;
            try { return body(); }
            finally
            {
                Runtime.CurrentOwner = previousOwner;
                Runtime.CurrentObserver = previousObserver;
            }
        }

        public override string ToString() => GetType().Name + "(" + (Name ?? "") + ")";
    }
}
