namespace Transpose.SystemTextJson.Tests;

/// <summary>
/// JsonObjectCreationHandling.Populate: a member that already holds an instance is filled in rather than
/// replaced, set by the member's attribute, the type's attribute or JsonSerializerOptions.PreferredObjectCreationHandling.
/// </summary>
[TestClass]
public sealed class ObjectCreationHandlingTests : JsonTestBase
{
    private const string USINGS = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Text.Json;
        using System.Text.Json.Serialization;

        public class Point
        {
            public int X { get; set; } = 1;
            public int Y { get; set; }
        }

        """;

    /// <summary>Each populatable shape through the member's attribute: list, set, dictionary, object, the interfaces, a getter-only member, a field.</summary>
    [TestMethod]
    public async Task TheMemberAttributeFillsWhatTheMemberHolds() => await RunAndCompare(USINGS + """
        public class Holder
        {
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string>            List    { get; set; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string>            GetOnly { get; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string>            Private { get; private set; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public HashSet<string>         Set     { get; set; } = new HashSet<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public ICollection<string>     Coll    { get; set; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public IList<string>           IList   { get; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Dictionary<string, int> Map     { get; set; } = new Dictionary<string, int> { ["k"] = 1, ["m"] = 2 };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public IDictionary<string, int> IMap   { get; set; } = new Dictionary<string, int> { ["s"] = 1 };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Point                   Point   { get; set; } = new Point();
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Point                   Fixed   { get; } = new Point();
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<Point>             Points  { get; set; } = new List<Point> { new Point() };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public readonly List<string>   Field = new List<string> { "seed" };
        }

        public static class Program
        {
            public static void Main()
            {
                var h = JsonSerializer.Deserialize<Holder>(
                    "{\"List\":[\"a\"],\"GetOnly\":[\"b\"],\"Private\":[\"c\"],\"Set\":[\"seed\",\"d\"],\"Coll\":[\"e\"],\"IList\":[\"f\"]," +
                    "\"Map\":{\"k\":5,\"n\":6},\"IMap\":{\"k\":7},\"Point\":{\"Y\":2},\"Fixed\":{\"Y\":3},\"Points\":[{\"Y\":9}],\"Field\":[\"g\"]}",
                    new JsonSerializerOptions { IncludeFields = true });

                Console.WriteLine(string.Join(",", h.List) + "|" + string.Join(",", h.GetOnly) + "|" + string.Join(",", h.Private));
                Console.WriteLine(string.Join(",", h.Set.OrderBy(s => s)) + "|" + string.Join(",", h.Coll) + "|" + string.Join(",", h.IList));
                Console.WriteLine(string.Join(",", h.Map.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)) + "|" + string.Join(",", h.IMap.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value)));
                Console.WriteLine(h.Point.X + "," + h.Point.Y + "|" + h.Fixed.X + "," + h.Fixed.Y + "|" + string.Join(";", h.Points.Select(p => p.X + "," + p.Y)));
                Console.WriteLine(string.Join(",", h.Field));
            }
        }
        """);

    /// <summary>The type's attribute applies to every member that can be populated, leaves an array on Replace, and a member's own Replace wins.</summary>
    [TestMethod]
    public async Task TheTypeAttributeAppliesToWhatCanBePopulated() => await RunAndCompare(USINGS + """
        [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
        public class Holder
        {
            public List<string> List   { get; set; } = new List<string> { "seed" };
            public string[]     Array  { get; set; } = new[] { "seed" };
            public Point        Point  { get; set; } = new Point();
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
            public List<string> Own    { get; set; } = new List<string> { "seed" };
        }

        public class Outer { public Holder Inner { get; set; } }

        public static class Program
        {
            public static void Main()
            {
                var h = JsonSerializer.Deserialize<Holder>("{\"List\":[\"a\"],\"Array\":[\"b\"],\"Point\":{\"Y\":2},\"Own\":[\"c\"]}");
                Console.WriteLine(string.Join(",", h.List) + "|" + string.Join(",", h.Array) + "|" + h.Point.X + "," + h.Point.Y + "|" + string.Join(",", h.Own));

                var o = JsonSerializer.Deserialize<Outer>("{\"Inner\":{\"List\":[\"d\"]}}");
                Console.WriteLine(string.Join(",", o.Inner.List));
            }
        }
        """);

    /// <summary>The options' preference: populatable members are filled, an array and an IEnumerable are replaced, nested objects follow it too.</summary>
    [TestMethod]
    public async Task TheOptionsPreference() => await RunAndCompare(USINGS + """
        public class Inner
        {
            public List<string> List { get; set; } = new List<string> { "seed" };
            public string       Tag  { get; set; } = "kept";
        }

        public class Holder
        {
            public List<string>        List    { get; set; } = new List<string> { "seed" };
            public List<string>        GetOnly { get; } = new List<string> { "seed" };
            public string[]            Array   { get; set; } = new[] { "seed" };
            public IEnumerable<string> Seq     { get; set; } = new List<string> { "seed" };
            public int                 Number  { get; set; } = 4;
            public Inner               Inner   { get; set; } = new Inner();
        }

        public static class Program
        {
            public static void Main()
            {
                var options = new JsonSerializerOptions { PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate };
                Console.WriteLine(new JsonSerializerOptions().PreferredObjectCreationHandling + "/" + new JsonSerializerOptions(options).PreferredObjectCreationHandling);

                var h = JsonSerializer.Deserialize<Holder>("{\"List\":[\"a\"],\"GetOnly\":[\"b\"],\"Array\":[\"c\"],\"Seq\":[\"d\"],\"Number\":5,\"Inner\":{\"List\":[\"e\"]}}", options);
                Console.WriteLine(string.Join(",", h.List) + "|" + string.Join(",", h.GetOnly) + "|" + string.Join(",", h.Array) + "|" + string.Join(",", h.Seq) + "|" + h.Number);
                Console.WriteLine(string.Join(",", h.Inner.List) + "|" + h.Inner.Tag);

                Console.WriteLine(string.Join(",", JsonSerializer.Deserialize<List<string>>("[\"x\"]", options)));

                var plain = JsonSerializer.Deserialize<Holder>("{\"List\":[\"a\"],\"GetOnly\":[\"b\"]}");
                Console.WriteLine(string.Join(",", plain.List) + "|" + string.Join(",", plain.GetOnly));
            }
        }
        """);

    /// <summary>Null on either side: a JSON null replaces through the setter and fails without one; a member holding null gets a new instance if it can.</summary>
    [TestMethod]
    public async Task NullsOnEitherSide() => await RunAndCompare(USINGS + """
        public class Holder
        {
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> Settable { get; set; } = new List<string> { "seed" };
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> Empty    { get; set; }
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> NoSetter { get; }
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> GetOnly  { get; } = new List<string> { "seed" };
        }

        public static class Program
        {
            public static void Main()
            {
                var h = JsonSerializer.Deserialize<Holder>("{\"Settable\":null,\"Empty\":[\"a\"],\"NoSetter\":[\"b\"]}");
                Console.WriteLine((h.Settable == null) + "|" + string.Join(",", h.Empty) + "|" + (h.NoSetter == null));

                try
                {
                    JsonSerializer.Deserialize<Holder>("{\"GetOnly\":null}");
                    Console.WriteLine("no exception");
                }
                catch (InvalidOperationException)
                {
                    Console.WriteLine("InvalidOperationException");
                }
            }
        }
        """);

    /// <summary>A struct is filled on a copy and written back through its setter; without a setter the type's attribute leaves it alone.</summary>
    [TestMethod]
    public async Task AStructMemberIsWrittenBack() => await RunAndCompare(USINGS + """
        public struct Size
        {
            public int W { get; set; }
            public int H { get; set; }
        }

        public class Holder
        {
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Size Size { get; set; } = new Size { W = 1 };
        }

        [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
        public class Fixed
        {
            public Size Size { get; } = new Size { W = 1 };
        }

        public static class Program
        {
            public static void Main()
            {
                var h = JsonSerializer.Deserialize<Holder>("{\"Size\":{\"H\":2}}");
                Console.WriteLine(h.Size.W + "," + h.Size.H);

                var f = JsonSerializer.Deserialize<Fixed>("{\"Size\":{\"H\":2}}");
                Console.WriteLine(f.Size.W + "," + f.Size.H);
            }
        }
        """);

    /// <summary>
    /// What System.Text.Json refuses: the member's attribute on a type that cannot be populated, and an attribute asking
    /// to populate the members of a type read through a parameterized constructor. The options' preference passes over
    /// such a type instead, as a declaring type and as a member's type.
    /// </summary>
    [TestMethod]
    public async Task WhatCannotBePopulatedFails() => await RunAndCompare(USINGS + """
        public class OnArray    { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public string[] Items { get; set; } = new[] { "seed" }; }
        public class OnReadOnly { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public IReadOnlyList<string> Items { get; set; } = new List<string>(); }
        public class OnNumber   { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public int Value { get; set; } }
        public class OnString   { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public string Value { get; set; } }
        public class OnObject   { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public object Value { get; set; } = new object(); }
        public struct Size      { public int W { get; set; } }
        public class OnStruct   { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Size Size { get; } }
        public class NoGetter   { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> Items { private get; set; } = new List<string>(); }

        [JsonDerivedType(typeof(Derived), "d")] public class Base { public int V { get; set; } }
        public class Derived : Base { }
        public class OnPolymorphic { [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public Base Value { get; set; } = new Base(); }

        public class WithCtor
        {
            public WithCtor(int z) { Z = z; }
            public int Z { get; }
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)] public List<string> Items { get; set; } = new List<string>();
        }

        public class CtorOnly
        {
            public CtorOnly(int z) { Z = z; }
            public int Z { get; }
            public List<string> Items { get; set; } = new List<string> { "seed" };
        }

        [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
        public class CtorOnType
        {
            public CtorOnType(int z) { Z = z; }
            public int Z { get; }
            public List<string> Items { get; set; } = new List<string> { "seed" };
        }

        public class HoldsCtorOnly
        {
            public CtorOnly     C { get; set; } = new CtorOnly(0);
            public List<string> L { get; set; } = new List<string> { "seed" };
        }

        public static class Program
        {
            static void Run(string label, Action read)
            {
                try
                {
                    read();
                    Console.WriteLine(label + ": ok");
                }
                catch (Exception e)
                {
                    Console.WriteLine(label + ": " + e.GetType().Name + (e is InvalidOperationException && e.Message.Contains("Populate but") ? " " + e.Message.Substring(e.Message.IndexOf("Populate but")) : ""));
                }
            }

            public static void Main()
            {
                Run("array",       () => JsonSerializer.Deserialize<OnArray>("{}"));
                Run("readonly",    () => JsonSerializer.Deserialize<OnReadOnly>("{}"));
                Run("number",      () => JsonSerializer.Deserialize<OnNumber>("{}"));
                Run("string",      () => JsonSerializer.Deserialize<OnString>("{}"));
                Run("object",      () => JsonSerializer.Deserialize<OnObject>("{}"));
                Run("struct",      () => JsonSerializer.Deserialize<OnStruct>("{}"));
                Run("no getter",   () => JsonSerializer.Deserialize<NoGetter>("{}"));
                Run("polymorphic", () => JsonSerializer.Deserialize<OnPolymorphic>("{}"));
                Run("ctor",        () => JsonSerializer.Deserialize<WithCtor>("{\"Z\":1}"));

                var options = new JsonSerializerOptions { PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate };
                Run("ctor, options", () => Console.WriteLine(string.Join(",", JsonSerializer.Deserialize<CtorOnly>("{\"Z\":1,\"Items\":[\"a\"]}", options).Items)));
                Run("ctor, type",    () => JsonSerializer.Deserialize<CtorOnType>("{\"Z\":1}"));

                var holder = JsonSerializer.Deserialize<HoldsCtorOnly>("{\"C\":{\"Z\":1,\"Items\":[\"b\"]},\"L\":[\"c\"]}", options);
                Console.WriteLine(holder.C.Z + "|" + string.Join(",", holder.C.Items) + "|" + string.Join(",", holder.L));
            }
        }
        """);
}
