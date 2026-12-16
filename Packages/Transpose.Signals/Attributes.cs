using System;

namespace Transpose.Signals
{
    /// <summary>
    /// Makes a <c>partial</c> property reactive. The source generator in this package implements it
    /// over a <see cref="State{T}"/> named after the property, and adds a <c>{Property}State</c>
    /// property that returns that state. Give it an initial value in the constructor.
    /// </summary>
    /// <example><code>
    /// [Signal] public partial string Title { get; set; }
    /// </code></example>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    public sealed class SignalAttribute : Attribute { }

    /// <summary>
    /// Makes a get-only <c>partial</c> property a derived value. The source generator implements it over
    /// a detached <see cref="Computed{T}"/> that calls the method named by <see cref="Method"/>
    /// (default: <c>Compute{Property}</c>), and adds a <c>{Property}Computed</c> property.
    /// </summary>
    /// <example><code>
    /// [Memo] public partial int Total { get; }
    /// private int ComputeTotal() => Lines.Sum(l => l.Amount);
    /// </code></example>
    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    public sealed class MemoAttribute : Attribute
    {
        public MemoAttribute(string method = null) { Method = method; }

        /// <summary>The instance method, with no parameters, that computes the value.</summary>
        public string Method { get; }
    }

    /// <summary>
    /// Makes every <c>partial</c> property of a <c>partial</c> class reactive: a get/set property is a
    /// <see cref="SignalAttribute"/> property and a get-only one marked <see cref="MemoAttribute"/> stays a memo.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class StoreAttribute : Attribute { }
}
