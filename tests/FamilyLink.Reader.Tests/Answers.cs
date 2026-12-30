using System.Text.Json;
using System.Text.Json.Nodes;
using FamilyLink.Core;

namespace FamilyLink.Reader.Tests;

/// <summary>
/// Answers in the format of Google, with invented ids and names. They are for Friday 25 December 2026, in Zagreb.
/// </summary>
internal static class Answers
{
  public const string Phone = "device-phone";
  public const string Tablet = "device-tablet";
  public const string Bedtime = "11111111-1111-4111-8111-111111111111";
  public const string SchoolTime = "22222222-2222-4222-8222-222222222222";

  public static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");
  public static readonly DateTimeOffset Now = At(25, 18);

  public static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(1));

  /// <summary>Google sends moments as text.</summary>
  public static string Moment(DateTimeOffset at) => at.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

  /// <summary>
  /// Bedtime and school time on, a daily limit of 2 hours from Monday to Friday that starts again at 04:00, and no
  /// changes for one day.
  /// </summary>
  public static JsonNode Weekly(params JsonNode[] changes) => JsonNode.Parse($$"""
    [
      [null, "1790000000000"],
      [
        [2, [
          ["CAEQBA", 4, 2, [21, 30], [6], "1790000000000", "1790000000000", "{{Bedtime}}"],
          ["CAEQBQ", 5, 2, [22], [8, 30], "1790000000000", "1790000000000", "{{Bedtime}}"],
          ["CAEQBg", 6, 1, [23], [], "1790000000000", "1790000000000", "{{Bedtime}}"],
          ["CAMQBSI", 5, 2, [7, 20], [15], "1790000000000", "1790000000000", "{{SchoolTime}}"]
        ], "1790000000000", "1790000000000", 1],
        [[2, [4], [
          ["CAEQAQ", 1, 2, 120, "1790000000000", "1790000000000"],
          ["CAEQAg", 2, 2, 120, "1790000000000", "1790000000000"],
          ["CAEQAw", 3, 2, 120, "1790000000000", "1790000000000"],
          ["CAEQBA", 4, 2, 120, "1790000000000", "1790000000000"],
          ["CAEQBQ", 5, 2, 120, "1790000000000", "1790000000000"],
          ["CAEQBg", 6, 1, 240, "1790000000000", "1790000000000"]
        ], "1790000000000", "1790000000000"]],
        {{new JsonArray(changes).ToJsonString()}},
        null,
        [1],
        [
          ["{{Bedtime}}", 1, 2, ["1790000000", 1000]],
          ["{{SchoolTime}}", 2, 2, ["1790000000", 1000]]
        ]
      ]
    ]
    """)!;

  /// <summary>A phone and a tablet, with what a parent last did to the phone and its daily limit today.</summary>
  public static JsonNode Applied(JsonNode? phoneAction = null, int phoneLimit = 120, DateTimeOffset? limitChanged = null) => new JsonArray(null, new JsonArray(
    Device(Phone, phoneAction, phoneLimit, limitChanged),
    Device(Tablet, null, 120)));

  private static JsonArray Device(string id, JsonNode? action, int limit, DateTimeOffset? limitChanged = null)
  {
    var device = new JsonArray();
    for (var i = 0; i < 34; i++)
    {
      device.Add(null);
    }
    device[0] = action;
    // The hours of bedtime have the same key as the daily limit, but are longer.
    device[3] = JsonNode.Parse($"""["CAEQBQ", 5, 2, [22], [8, 30], "1790000000000", "1790000000000", "{Bedtime}"]""");
    device[5] = JsonNode.Parse($"""["CAEQBQ", 5, 2, {limit}, "1790000000000", "{(limitChanged is { } at ? Moment(at) : "1790000000000")}"]""");
    device[15] = JsonNode.Parse("""["CAEQBQ", 5, 2, 999, "1790000000000", "1790000000000"]""");
    device[20] = "3600000";
    device[25] = id;
    return device;
  }

  /// <summary>What a parent did to a device by hand.</summary>
  public static JsonNode Action(int type, DateTimeOffset at) =>
    JsonNode.Parse($"""["33333333-3333-4333-8333-333333333333", "{Moment(at)}", {type}, "{Phone}", "", null, null, null, "1"]""")!;

  public static JsonNode AndroidBonus(DateTimeOffset at, int minutes) => JsonNode.Parse(
    $"""["33333333-3333-4333-8333-333333333333", "{Moment(at)}", 10, "{Phone}", "", null, null, null, "1", null, null, null, null, [["{minutes * 60}"]]]""")!;

  public static JsonNode ChromebookBonus(DateTimeOffset at, int minutes) => JsonNode.Parse(
    $"""["33333333-3333-4333-8333-333333333333", "{Moment(at)}", 6, "{Phone}", "", null, null, null, "1", null, ["{minutes * 60_000}"]]""")!;

  /// <summary>A change to the bedtime or school time of one day.</summary>
  public static JsonNode Change(DateTimeOffset at, string change, int type = 9) => JsonNode.Parse(
    $"""["44444444-4444-4444-8444-444444444444", "{Moment(at)}", {type}, "", "", null, null, null, "1", null, null, null, {change}]""")!;

  /// <summary>Another daily limit for one day, or none when it is not on. The keys end with the weekday, from Monday on.</summary>
  public static JsonNode LimitChange(DateTimeOffset at, int minutes, bool on = true, string device = Phone, string key = "CAEQBQ") => JsonNode.Parse(
    $"""["66666666-6666-4666-8666-666666666666", "{Moment(at)}", 8, "{device}", "", null, null, null, "1", null, null, [{(on ? 2 : 1)}, {minutes}, "{key}"]]""")!;

  public static IReadOnlyDictionary<string, ScreenTimeRules> Read(JsonNode weekly, JsonNode? applied = null, DateTimeOffset? now = null) =>
    TimeLimits.Read(Part(weekly, "timeLimit"), Part(applied ?? Applied(), "appliedTimeLimits"), now ?? Now, Zagreb);

  public static AnswerPart Part(JsonNode? answer, string place) => new(JsonSerializer.SerializeToElement(answer), place);
}
