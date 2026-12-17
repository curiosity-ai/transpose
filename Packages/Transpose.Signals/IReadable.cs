namespace Transpose.Signals
{
    /// <summary>
    /// A reactive value that can be read: a <see cref="State{T}"/>, a <see cref="Computed{T}"/> or an
    /// <see cref="AsyncState{T}"/>. Lets a library take any of them through one parameter.
    /// </summary>
    public interface IReadable<out T>
    {
        /// <summary>The current value. Reading it inside a computation makes it a dependency.</summary>
        T Value { get; }

        /// <summary>The current value, without tracking.</summary>
        T Peek();
    }
}
