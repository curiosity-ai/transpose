using System;

namespace Transpose.Core
{
    /// <summary>
    /// Weak references and the static half of <c>Promise</c>: what a library needs to hold an object
    /// without keeping it alive (a cache, an owner tree), to learn when one has been collected, and to
    /// schedule work as a microtask. <c>WeakRef</c> and <c>FinalizationRegistry</c> are ES2021,
    /// <c>WeakMap</c> ES2015; every engine Transpose targets has them.
    /// </summary>
    public static partial class es5
    {
        /// <summary>A reference that does not keep <typeparamref name="T"/> alive.</summary>
        [IgnoreCast]
        [IgnoreGeneric(AllowInTypeScript = true)]
        [Name("WeakRef")]
        public class WeakRef<T> : IObject where T : class
        {
            public extern WeakRef(T target);

            /// <summary>The target, or null (JavaScript <c>undefined</c>) once it has been collected.</summary>
            public virtual extern T deref();
        }

        /// <summary>
        /// Calls <c>cleanup</c> with the held value some time after a registered target has been
        /// collected. The call is not guaranteed (a page can close first), so it is for releasing
        /// resources early, never for correctness.
        /// </summary>
        [IgnoreCast]
        [IgnoreGeneric(AllowInTypeScript = true)]
        [Name("FinalizationRegistry")]
        public class FinalizationRegistry<THeld> : IObject
        {
            public extern FinalizationRegistry(Action<THeld> cleanup);

            public virtual extern void register(object target, THeld heldValue);

            public virtual extern void register(object target, THeld heldValue, object unregisterToken);

            public virtual extern bool unregister(object unregisterToken);
        }

        /// <summary>A map whose keys are held weakly: an entry goes away with its key.</summary>
        [IgnoreCast]
        [IgnoreGeneric(AllowInTypeScript = true)]
        [Name("WeakMap")]
        public class WeakMap<K, V> : IObject where K : class
        {
            public extern WeakMap();

            public virtual extern bool delete(K key);

            public virtual extern V get(K key);

            public virtual extern bool has(K key);

            public virtual extern es5.WeakMap<K, V> set(K key, V value);
        }

        /// <summary>
        /// The static members of the global <c>Promise</c>. <see cref="Promise{T}"/> is the instance
        /// side; a generic class cannot carry these without a type argument at every call.
        /// </summary>
        [Name("Promise")]
        public static class Promise
        {
            public static extern es5.Promise<T> resolve<T>(T value);

            public static extern es5.Promise<Transpose.Core.Void> resolve();

            public static extern es5.Promise<T> reject<T>(object reason);

            public static extern es5.Promise<T[]> all<T>(params es5.Promise<T>[] values);

            public static extern es5.Promise<T> race<T>(params es5.Promise<T>[] values);
        }
    }

    public static partial class dom
    {
        /// <summary>
        /// Runs <paramref name="callback"/> as a microtask: after the current task and its other
        /// microtasks, before the browser renders. Also on <c>window</c> (<see cref="dom.Window"/>),
        /// but a global here, so code that runs in a worker or on Node can reach it too.
        /// </summary>
        public static extern void queueMicrotask(Action callback);
    }
}
