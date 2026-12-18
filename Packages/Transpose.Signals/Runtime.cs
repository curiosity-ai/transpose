using System;
using System.Collections.Generic;
using Transpose;

namespace Transpose.Signals
{
    /// <summary>
    /// The shared state of the reactive graph: who is reading right now, who owns what is being
    /// created, and the queue of watches waiting for the next flush.
    ///
    /// <para>
    /// A write is visible to the next read at once. What is batched is the reaction: a write marks the
    /// watches that depend on it and schedules <b>one</b> flush as a microtask, so ten writes in one
    /// event handler run each affected watch once, before the browser paints. A
    /// <see cref="Computed{T}"/> is pulled, not pushed: reading one recomputes it if a source changed
    /// since it last ran, so a read straight after a write never sees a stale derived value.
    /// </para>
    /// </summary>
    internal static class Runtime
    {
        /// <summary>The computation that is collecting dependencies, or null outside one (or inside
        /// <see cref="Signals.Untrack{T}"/>).</summary>
        internal static Observer CurrentObserver;

        /// <summary>What a node created right now belongs to, or null for a detached node.</summary>
        internal static Owner CurrentOwner;

        /// <summary>Incremented by every write that changes a value. An unobserved computed compares
        /// it with the version it last checked, to skip its sources when nothing at all changed.</summary>
        internal static long GlobalVersion;

        private static readonly List<Watch> Queue = new List<Watch>();
        private static bool _scheduled;
        private static bool _flushing;
        private static Action<Action> _scheduler;

        /// <summary>A watch whose sources may have changed. Runs at the next flush.</summary>
        internal static void Enqueue(Watch watch)
        {
            if (watch.Queued) return;
            watch.Queued = true;
            Queue.Add(watch);
            Schedule();
        }

        private static void Schedule()
        {
            if (_scheduled || _flushing) return;
            _scheduled = true;
            if (_scheduler != null) _scheduler(Flush);
            else QueueMicrotask(Flush);
        }

        internal static void SetScheduler(Action<Action> scheduler) => _scheduler = scheduler;

        /// <summary>The most times one watch may run in one flush. A watch that writes to something it
        /// reads would otherwise run for ever; past this it is stopped for the flush and the cycle is
        /// reported as its error, so the nearest error boundary shows it.</summary>
        internal const int MaxRunsPerWatch = 100;

        /// <summary>The most watch runs one flush allows in all, a last guard against a cycle that goes
        /// through many watches.</summary>
        internal const int MaxRunsPerFlush = 100000;

        private static long _flushId;

        internal static void Flush()
        {
            _scheduled = false;
            if (_flushing) return;
            _flushing = true;
            var flushId = ++_flushId;
            var runs = 0;
            try
            {
                while (Queue.Count > 0)
                {
                    // Creation order: a parent runs before its children, and a child its parent's
                    // rerun disposes is skipped rather than run once more on its way out.
                    var batch = Queue.ToArray();
                    Queue.Clear();
                    Array.Sort(batch, (a, b) => a.Id.CompareTo(b.Id));
                    foreach (var watch in batch)
                    {
                        watch.Queued = false;
                        if (watch.IsDisposed) continue;

                        if (watch.FlushId != flushId)
                        {
                            watch.FlushId = flushId;
                            watch.RunsInFlush = 0;
                        }

                        if (++watch.RunsInFlush > MaxRunsPerWatch || ++runs > MaxRunsPerFlush)
                        {
                            watch.Skip();
                            watch.HandleError(new InvalidOperationException(
                                "Transpose.Signals: '" + watch.Name + "' kept changing a value it depends on ("
                                + (watch.RunsInFlush > MaxRunsPerWatch ? MaxRunsPerWatch + " runs of it" : MaxRunsPerFlush + " runs in all")
                                + " in one flush); it is stopped until a value it reads changes again."));
                            continue;
                        }

                        watch.RunIfStale();
                    }
                }
            }
            finally
            {
                _flushing = false;
            }
        }

        private static long _nextId;
        internal static long NextId() => ++_nextId;

        /// <summary>
        /// Reports an exception that no <see cref="Scope"/> handled. The default writes it to the
        /// console; <see cref="Signals.SetUnhandledErrorHandler"/> replaces it.
        /// </summary>
        internal static Action<Exception> UnhandledError;

        internal static void ReportUnhandled(Exception ex)
        {
            if (UnhandledError != null) UnhandledError(ex);
            else ConsoleError("Transpose.Signals: unhandled error in a watch: " + ex.Message, ex);
        }

        internal static Action<string> Warning;

        internal static void Warn(string message)
        {
            if (Warning != null) Warning(message);
            else ConsoleWarn(message);
        }

        [Template("queueMicrotask({callback})")]
        private static extern void QueueMicrotask(Action callback);

        [Template("console.error({message}, {ex})")]
        private static extern void ConsoleError(string message, object ex);

        [Template("console.warn({message})")]
        private static extern void ConsoleWarn(string message);
    }
}
