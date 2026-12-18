using System;
using System.Runtime.CompilerServices;

namespace Transpose.Signals
{
    /// <summary>
    /// Runs a side effect now, and again whenever a value it read changes. Reruns are batched: every
    /// write in one task marks the watch once, and it runs once in the flush that follows (a microtask,
    /// so before the browser paints). Watches run in creation order, so an outer watch runs before the
    /// watches it created, and a watch its parent's rerun disposes does not run on its way out.
    ///
    /// <para>
    /// A watch owns what it creates while it runs: before each rerun, and when it is disposed, those
    /// are disposed and its <see cref="Signals.OnCleanup"/> callbacks run. An exception goes to the
    /// nearest <see cref="Scope"/> with an error handler, or to the unhandled-error handler.
    /// </para>
    /// </summary>
    public sealed class Watch : Observer
    {
        private readonly Action _fn;
        private bool _stale;
        internal bool Queued;

        // How many times the watch ran in the flush numbered FlushId (see Runtime.Flush).
        internal long FlushId;
        internal int RunsInFlush;

        /// <param name="fn">The side effect. What it reads becomes its dependencies.</param>
        /// <param name="name">A name for diagnostics. Defaults to the text of <paramref name="fn"/>.</param>
        public Watch(Action fn, string name = null, [CallerArgumentExpression("fn")] string expression = null)
            : base(attach: true)
        {
            _fn = fn ?? throw new ArgumentNullException(nameof(fn));
            Name = name ?? expression;
            Subscribed = true;
            Run();
        }

        internal override void Notify()
        {
            if (_stale || IsDisposed) return;
            _stale = true;
            Runtime.Enqueue(this);
        }

        internal void RunIfStale()
        {
            if (!_stale || IsDisposed) return;
            _stale = false;
            if (SourcesChanged()) Run();
        }

        /// <summary>Drops a pending rerun without running it (the flush stopped a cycle).</summary>
        internal void Skip() => _stale = false;

        private void Run()
        {
            ResetChildren();
            try
            {
                RunTracked(() => { _fn(); return true; });
            }
            catch (Exception ex)
            {
                HandleError(ex);
            }
            // A write during the first run reaches no one, because the subscriptions are made when the
            // run ends: catch it here, so a watch that changes what it reads is not left stale.
            if (!_stale && !IsDisposed && SourcesChanged()) Notify();
        }

        public override string ToString() => "Watch(" + (Name ?? "") + ")";
    }
}
