using System.Globalization;
using System.Text.Json;

namespace FamilyLink.Reader;

/// <summary>
/// A part of one of Google's answers that knows where it was found. Google mostly sends lists without names, so
/// anything that is not as expected has to be reported with its exact place. The report never contains the value,
/// as that could be personal.
/// </summary>
internal readonly struct AnswerPart(JsonElement? value, string place)
{
  /// <summary>Google leaves out what is empty, or sends null for it.</summary>
  public bool IsMissing => value is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };

  public bool IsList => value is { ValueKind: JsonValueKind.Array };

  /// <summary>Whether this is text that says something.</summary>
  public bool IsText => value is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 };

  public int Length => IsList ? value!.Value.GetArrayLength() : throw Unexpected();

  /// <summary>An item of a list. Missing when the list is missing itself, or ends before it.</summary>
  public AnswerPart this[int index]
  {
    get
    {
      var itemPlace = $"{place}[{index}]";
      return IsMissing || index >= Length ? new(null, itemPlace) : new(value!.Value[index], itemPlace);
    }
  }

  /// <summary>A named value. Missing when the object is missing itself, or does not have it.</summary>
  public AnswerPart this[string name]
  {
    get
    {
      var itemPlace = $"{place}.{name}";
      if (IsMissing)
      {
        return new(null, itemPlace);
      }
      return value is { ValueKind: JsonValueKind.Object } o ? new(o.TryGetProperty(name, out var item) ? item : null, itemPlace) : throw Unexpected();
    }
  }

  /// <summary>The items of a list, or none when it is missing.</summary>
  public IEnumerable<AnswerPart> Items()
  {
    var list = this;
    return IsMissing ? [] : Enumerable.Range(0, Length).Select(i => list[i]);
  }

  /// <summary>This list, and every list inside it.</summary>
  public IEnumerable<AnswerPart> Lists() => IsList ? Items().SelectMany(i => i.Lists()).Prepend(this) : [];

  public string Text() => IsText ? value!.Value.GetString()! : throw Unexpected();

  public bool Truth() => value switch
  {
    { ValueKind: JsonValueKind.True } => true,
    { ValueKind: JsonValueKind.False } => false,
    _ => throw Unexpected(),
  };

  public long Number() => TryNumber() ?? throw Unexpected();

  /// <summary>Google sends large numbers as text.</summary>
  public long? TryNumber() => value switch
  {
    { ValueKind: JsonValueKind.Number } v when v.TryGetInt64(out var number) => number,
    { ValueKind: JsonValueKind.String } v when long.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
    _ => null,
  };

  public bool IsOn() => Number() switch { 2 => true, 1 => false, _ => throw Unexpected() };

  /// <summary>Google counts Monday as 1 and Sunday as 7.</summary>
  public DayOfWeek Weekday() => Number() is >= 1 and <= 7 and var day ? (DayOfWeek)(day % 7) : throw Unexpected();

  /// <summary>Hours and minutes. Google leaves out zeros, so midnight arrives as an empty list.</summary>
  public TimeOnly Time()
  {
    if (Length > 2)
    {
      throw Unexpected();
    }
    var hour = this[0].IsMissing ? 0 : this[0].Number();
    var minute = this[1].IsMissing ? 0 : this[1].Number();
    return hour is >= 0 and < 24 && minute is >= 0 and < 60 ? new((int)hour, (int)minute) : throw Unexpected();
  }

  /// <summary>Milliseconds since 1970.</summary>
  public DateTimeOffset Moment()
  {
    var milliseconds = Number();
    // Anything outside these years was not meant as a time.
    return IsMoment(milliseconds) ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) : throw Unexpected();
  }

  public static bool IsMoment(long? milliseconds) => milliseconds is > 1_000_000_000_000 and < 10_000_000_000_000;

  public FamilyLinkException Unexpected() =>
    new(ReadProblem.NotUnderstood, $"Family Link's answer has changed, and this program does not understand it: {place} is not as expected.");
}
