namespace Transpose.SystemTextJson.Tests;

/// <summary>
/// A <c>State&lt;T&gt;</c> member is read and written as its <c>T</c>, a <c>StateList&lt;T&gt;</c> member as an
/// array. Translated only: Transpose.Signals has no .NET counterpart to compare against.
/// </summary>
[TestClass]
public sealed class SignalsMemberTests : JsonTestBase
{
    private const string Types = """
        using System;
        using System.Linq;
        using System.Text.Json;
        using Transpose.Signals;

        public class Card
        {
            public int Id { get; set; }
            public State<string> Title { get; } = new State<string>("");
        }

        public class Board
        {
            public int Id { get; set; }
            public State<string> Name { get; } = new State<string>("none");
            public State<int> Count { get; set; } = new State<int>(0);
            public State<Card> Current { get; } = new State<Card>(null);
            public StateList<Card> Cards { get; } = new StateList<Card>();
            public State<string> Missing { get; set; }
        }

        """;

    [TestMethod]
    public async Task ReadsStateMembersFromPlainValues() => await RunJsWithSignals(Types + """
        public static class Program
        {
            public static void Main()
            {
                var board = JsonSerializer.Deserialize<Board>(
                    "{\"Id\":7,\"Name\":\"Q3\",\"Count\":2,\"Current\":{\"Id\":1,\"Title\":\"milk\"},\"Cards\":[{\"Id\":1,\"Title\":\"milk\"},{\"Id\":2,\"Title\":\"tea\"}],\"Missing\":\"made\"}");
                Console.WriteLine(board.Id + " " + board.Name.Value + " " + board.Count.Value + " " + board.Missing.Value);
                Console.WriteLine(board.Current.Value.Id + " " + board.Current.Value.Title.Value);
                Console.WriteLine(string.Join(",", board.Cards.Peek().Select(c => c.Id + ":" + c.Title.Value)));
            }
        }
        """, """
        7 Q3 2 made
        1 milk
        1:milk,2:tea
        """);

    [TestMethod]
    public async Task WritesStateMembersAsPlainValues() => await RunJsWithSignals(Types + """
        public static class Program
        {
            public static void Main()
            {
                var card = new Card { Id = 1 };
                card.Title.Value = "milk";
                var board = new Board { Id = 7 };
                board.Name.Value = "Q3";
                board.Current.Value = card;
                board.Cards.Add(card);
                Console.WriteLine(JsonSerializer.Serialize(board));
                Console.WriteLine(JsonSerializer.Serialize(new State<int>(5)));
                Console.WriteLine(JsonSerializer.Deserialize<State<int>>("5").Value);
            }
        }
        """, """
        {"Id":7,"Name":"Q3","Count":0,"Current":{"Id":1,"Title":"milk"},"Cards":[{"Id":1,"Title":"milk"}],"Missing":null}
        5
        5
        """);

    [TestMethod]
    public async Task NullSetsTheValueAndKeepsTheState() => await RunJsWithSignals(Types + """
        public static class Program
        {
            public static void Main()
            {
                var board = JsonSerializer.Deserialize<Board>("{\"Name\":null,\"Current\":null,\"Cards\":null}");
                Console.WriteLine((board.Name != null) + " " + (board.Name.Value == null) + " " + (board.Current.Value == null) + " " + board.Cards.Count);
            }
        }
        """, """
        True True True 0
        """);
}
