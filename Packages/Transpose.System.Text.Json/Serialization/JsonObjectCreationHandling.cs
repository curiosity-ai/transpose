using System;

namespace System.Text.Json.Serialization
{
    /// <summary>How a member that already holds a value is deserialized.</summary>
    public enum JsonObjectCreationHandling
    {
        /// <summary>A new instance is created and assigned to the member. This is the default.</summary>
        Replace = 0,

        /// <summary>
        /// The instance the member already holds is filled in: a collection gets the JSON elements added to
        /// it, an object gets the JSON members written to it. A member that is null still gets a new instance.
        /// </summary>
        Populate = 1
    }

    /// <summary>
    /// Sets <see cref="JsonObjectCreationHandling"/> for one member, or for every member of a type. On a member
    /// whose type cannot be populated it fails; on a type, those members keep <see cref="JsonObjectCreationHandling.Replace"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
    public sealed class JsonObjectCreationHandlingAttribute : Attribute
    {
        /// <summary>Initializes a new instance with the handling to apply.</summary>
        public JsonObjectCreationHandlingAttribute(JsonObjectCreationHandling handling)
        {
            Handling = handling;
        }

        /// <summary>The handling to apply.</summary>
        public JsonObjectCreationHandling Handling { get; }
    }
}
