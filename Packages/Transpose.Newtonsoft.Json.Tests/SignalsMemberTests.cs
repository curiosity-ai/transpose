using System.Threading.Tasks;

namespace Transpose.Newtonsoft.Json.Tests;

/// <summary>
/// A <c>State&lt;T&gt;</c> member is read and written as its <c>T</c>, a <c>StateList&lt;T&gt;</c> member as an
/// array. Translated only: Transpose.Signals has no .NET counterpart to compare against.
/// </summary>
[TestClass]
public class SignalsMemberTests : JsonTestBase
{
    private const string Types = @"
using System;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Transpose.Signals;

public class Card
{
    public int Id;
    public State<string> Title = new State<string>("""");
}

public class Board
{
    public int Id;
    public State<string> Name = new State<string>(""none"");
    public State<int> Count = new State<int>(0);
    public State<Card> Current = new State<Card>(null);
    public StateList<Card> Cards = new StateList<Card>();
}
";

    [TestMethod]
    public async Task ReadsStateMembersFromPlainValues()
    {
        await RunJsWithSignals(Types + @"
public class App
{
    public static void Main()
    {
        var board = JsonConvert.DeserializeObject<Board>(
            ""{\""Id\"":7,\""Name\"":\""Q3\"",\""Count\"":2,\""Current\"":{\""Id\"":1,\""Title\"":\""milk\""},\""Cards\"":[{\""Id\"":1,\""Title\"":\""milk\""},{\""Id\"":2,\""Title\"":\""tea\""}]}"");
        Console.WriteLine(board.Id + "" "" + board.Name.Value + "" "" + board.Count.Value);
        Console.WriteLine(board.Current.Value.Id + "" "" + board.Current.Value.Title.Value);
        Console.WriteLine(string.Join("","", board.Cards.Peek().Select(c => c.Id + "":"" + c.Title.Value)));
    }
}", @"
7 Q3 2
1 milk
1:milk,2:tea
");
    }

    [TestMethod]
    public async Task WritesStateMembersAsPlainValues()
    {
        await RunJsWithSignals(Types + @"
public class App
{
    public static void Main()
    {
        var card = new Card { Id = 1 };
        card.Title.Value = ""milk"";
        var board = new Board { Id = 7 };
        board.Name.Value = ""Q3"";
        board.Current.Value = card;
        board.Cards.Add(card);
        Console.WriteLine(JsonConvert.SerializeObject(board));
        Console.WriteLine(JsonConvert.SerializeObject(new State<int>(5)));
        Console.WriteLine(JsonConvert.DeserializeObject<State<int>>(""5"").Value);
    }
}", @"
{""Id"":7,""Name"":""Q3"",""Count"":0,""Current"":{""Id"":1,""Title"":""milk""},""Cards"":[{""Id"":1,""Title"":""milk""}]}
5
5
");
    }

    [TestMethod]
    public async Task KeepsTheStateAMemberHoldsSoBindingsFollow()
    {
        // The State instance a member holds is given the new value, so a watch on it reruns. A State<Card>
        // gets a new Card, not the old one filled in: a reader of Current sees it reassigned.
        await RunJsWithSignals(Types + @"
public class App
{
    public static async Task Main()
    {
        var board = JsonConvert.DeserializeObject<Board>(""{\""Name\"":\""Q3\"",\""Current\"":{\""Id\"":1,\""Title\"":\""milk\""},\""Cards\"":[{\""Id\"":1}]}"");
        var name = board.Name;
        var cards = board.Cards;
        var first = board.Current.Value;
        var seen = new System.Collections.Generic.List<string>();
        new Watch(() => seen.Add(board.Name.Value + ""/"" + board.Current.Value.Title.Value + ""/"" + board.Cards.Count));
        JsonConvert.PopulateObject(""{\""Name\"":\""Q4\"",\""Current\"":{\""Id\"":2,\""Title\"":\""milk\""},\""Cards\"":[{\""Id\"":1},{\""Id\"":2}]}"", board);
        await Task.Delay(1);
        Console.WriteLine(ReferenceEquals(name, board.Name) + "" "" + ReferenceEquals(cards, board.Cards) + "" "" + ReferenceEquals(first, board.Current.Value));
        Console.WriteLine(string.Join("" | "", seen));
    }
}", @"
True True False
Q3/milk/1 | Q4/milk/2
");
    }

    [TestMethod]
    public async Task NullSetsTheValueAndKeepsTheState()
    {
        await RunJsWithSignals(Types + @"
public class App
{
    public static void Main()
    {
        var board = JsonConvert.DeserializeObject<Board>(""{\""Name\"":null,\""Current\"":null,\""Cards\"":null}"");
        Console.WriteLine((board.Name != null) + "" "" + (board.Name.Value == null) + "" "" + (board.Current.Value == null) + "" "" + board.Cards.Count);
    }
}", @"
True True True 0
");
    }
}
