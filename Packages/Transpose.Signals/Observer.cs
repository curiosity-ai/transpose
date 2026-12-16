using System;
using System.Collections.Generic;

namespace Transpose.Signals
{
    /// <summary>Something a reactive computation can read and depend on.</summary>
    internal interface ISource
    {
        /// <summary>Changes every time the value changes, and only then.</summary>
        long Version { get; }

        /// <summary>Brings the value up to date. A no-op for a <see cref="State{T}"/>; a
        /// <see cref="Computed{T}"/> recomputes if one of its own sources changed.</summary>
        void Refresh();

        void AddObserver(Observer observer);

        void RemoveObserver(Observer observer);
    }

    /// <summary>
    /// A computation that reads sources: a <see cref="Computed{T}"/> or a <see cref="Watch"/>. Each run
    /// records the sources it read and the version each had, so the next question "did anything I read
    /// change?" is a comparison of numbers rather than a rerun.
    /// </summary>
    public abstract class Observer : Owner
    {
        internal List<ISource> Sources = new List<ISource>();
        internal List<long> SourceVersions = new List<long>();
        private List<ISource> _newSources;
        private List<long> _newVersions;

        /// <summary>Whether this observer is in its sources' observer lists, so a write reaches it.
        /// Always true for a watch; true for a computed only while something observes it.</summary>
        internal bool Subscribed;

        protected Observer(bool attach) : base(attach) { }

        /// <summary>A source this observer depends on may have changed.</summary>
        internal abstract void Notify();

        /// <summary>Records a read of <paramref name="source"/> during the current run.</summary>
        internal void Track(ISource source)
        {
            if (_newSources == null) return;
            var count = _newSources.Count;
            if (count > 0 && ReferenceEquals(_newSources[count - 1], source)) return;
            if (_newSources.Contains(source)) return;
            _newSources.Add(source);
            _newVersions.Add(source.Version);
        }

        /// <summary>Pulls every recorded source up to date and answers whether any of them has a
        /// version other than the one this observer saw.</summary>
        internal bool SourcesChanged()
        {
            for (var i = 0; i < Sources.Count; i++)
            {
                var source = Sources[i];
                source.Refresh();
                if (source.Version != SourceVersions[i]) return true;
            }
            return false;
        }

        /// <summary>Runs <paramref name="body"/> as this observer: reads are recorded as its sources,
        /// and what it creates belongs to it. Replaces the source list and, while subscribed, moves the
        /// subscriptions to match.</summary>
        internal T RunTracked<T>(Func<T> body)
        {
            var previousObserver = Runtime.CurrentObserver;
            var previousOwner = Runtime.CurrentOwner;
            _newSources = new List<ISource>();
            _newVersions = new List<long>();
            Runtime.CurrentObserver = this;
            Runtime.CurrentOwner = this;
            try
            {
                return body();
            }
            finally
            {
                Runtime.CurrentObserver = previousObserver;
                Runtime.CurrentOwner = previousOwner;
                var oldSources = Sources;
                Sources = _newSources;
                SourceVersions = _newVersions;
                _newSources = null;
                _newVersions = null;
                if (Subscribed && !IsDisposed)
                {
                    foreach (var source in oldSources)
                        if (!Sources.Contains(source)) source.RemoveObserver(this);
                    foreach (var source in Sources)
                        if (!oldSources.Contains(source)) source.AddObserver(this);
                }
            }
        }

        internal void SubscribeToSources()
        {
            if (Subscribed) return;
            Subscribed = true;
            foreach (var source in Sources) source.AddObserver(this);
        }

        internal void UnsubscribeFromSources()
        {
            if (!Subscribed) return;
            Subscribed = false;
            foreach (var source in Sources) source.RemoveObserver(this);
        }

        protected override void OnDisposed() => UnsubscribeFromSources();
    }
}
