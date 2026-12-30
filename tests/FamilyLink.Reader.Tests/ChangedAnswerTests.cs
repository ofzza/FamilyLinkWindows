using System.Text.Json;
using System.Text.Json.Nodes;
using FamilyLink.Core;
using static FamilyLink.Reader.Tests.Answers;

namespace FamilyLink.Reader.Tests;

/// <summary>
/// Google can change its answers at any time. These tests replace every single part of an answer, and make sure that this
/// is either noticed or makes no difference. The worst outcome would be other rules without anybody noticing.
/// </summary>
public sealed class ChangedAnswerTests
{
  private static JsonNode FullWeekly() => Weekly(
    Change(At(25, 16), """[2, [21], [8, 30], "CAEQBQ"]"""),
    Change(At(25, 17), $"""[1, [7, 20], [15], null, [5, "{SchoolTime}"]]"""),
    LimitChange(At(25, 15), 30));

  private static JsonNode FullApplied() => Applied(AndroidBonus(At(25, 17), 45), phoneLimit: 30, limitChanged: At(25, 15));

  /// <summary>What Google leaves out itself, so that nobody can tell it from a change.</summary>
  private static readonly string[] MeansSomething =
  [
    // Nothing is set for one day, there are no devices, or a parent did nothing to one.
    "timeLimit[1][2]", "appliedTimeLimits[1]", "appliedTimeLimits[1][0][0]",
    // No daily limit was ever set, or its day starts at midnight.
    "timeLimit[1][1]", "timeLimit[1][1][0]", "timeLimit[1][1][0][1]",
    // The device has no other limit today than the weekly one.
    "appliedTimeLimits[1][0][5]",
    // Another id is another device. The one that the PC follows is then missing, which the program reports.
    "appliedTimeLimits[1][0][0][3]", "appliedTimeLimits[1][1][25]",
  ];

  public static TheoryData<string> Replacements => ["null", "\"?\"", "{}", "[]", "true", "-1", "[[[[]]]]"];

  [Theory]
  [MemberData(nameof(Replacements))]
  public void AChangedPart_IsNoticed_OrMakesNoDifference(string replacement)
  {
    var expected = Describe(Read(FullWeekly(), FullApplied()));
    var unnoticed = new List<string>();
    var noticed = 0;
    foreach (var (name, original) in new[] { ("timeLimit", FullWeekly()), ("appliedTimeLimits", FullApplied()) })
    {
      foreach (var path in Paths(original))
      {
        var changed = original.DeepClone();
        var parent = path[..^1].Aggregate(changed, (node, index) => node[index]!);
        parent[path[^1]] = JsonNode.Parse(replacement);
        try
        {
          var rules = name == "timeLimit" ? Read(changed, FullApplied()) : Read(FullWeekly(), changed);
          if (Describe(rules) != expected)
          {
            unnoticed.Add(name + string.Concat(path.Select(i => $"[{i}]")));
          }
        }
        catch (FamilyLinkException e)
        {
          Assert.Equal(ReadProblem.NotUnderstood, e.Problem);
          noticed++;
        }
      }
    }

    // An empty list stands for midnight, and a missing hour or minute for zero.
    List<string> unexpected = [.. unnoticed.Except(MeansSomething).Where(p => !(replacement is "null" or "[]" && IsTime(p)))];
    Assert.Empty(unexpected);
    Assert.True(noticed > 50, $"Only {noticed} changes were noticed.");
  }

  private static bool IsTime(string place) => System.Text.RegularExpressions.Regex.IsMatch(place,
    @"^timeLimit\[1\](\[0\]\[1\]\[\d\]\[[34]\]|\[1\]\[0\]\[1\]|\[2\]\[\d\]\[12\]\[[12]\])(\[\d\])?$");

  /// <summary>The way to every part of the answer.</summary>
  private static IEnumerable<int[]> Paths(JsonNode? node) => node is JsonArray list
    ? list.SelectMany((item, index) => Paths(item).Prepend([]).Select(rest => (int[])[index, .. rest]))
    : [];

  /// <summary>Records with lists in them are only equal when they are the same object.</summary>
  private static string Describe(IReadOnlyDictionary<string, ScreenTimeRules> devices) =>
    string.Join('\n', devices.Select(d => $"{d.Key}: {JsonSerializer.Serialize(d.Value with { Action = null })} {d.Value.Action}"));
}
