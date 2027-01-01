namespace FamilyLinkWindows;

/// <summary>From when until when something applies. It ends on the next day when the end is not later than the beginning.</summary>
internal readonly record struct Hours(TimeOnly From, TimeOnly To);

/// <summary>A value for each weekday that has one. Unlike dictionaries, two weeks with the same values are equal.</summary>
internal sealed class Week<T> : IEquatable<Week<T>> where T : struct
{
  /// <summary>From Monday on, as people count them.</summary>
  public static readonly IReadOnlyList<DayOfWeek> AllDays =
    [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

  public static Week<T> Empty { get; } = new([]);

  private readonly Dictionary<DayOfWeek, T> _days;

  private Week(Dictionary<DayOfWeek, T> days) => _days = days;

  public bool IsEmpty => _days.Count == 0;

  /// <summary>The value of a day, or <see langword="null"/> when it has none.</summary>
  public T? this[DayOfWeek day] => _days.TryGetValue(day, out var value) ? value : null;

  /// <summary>The days that have a value, from Monday on.</summary>
  public IEnumerable<(DayOfWeek Day, T Value)> Days => AllDays.Where(_days.ContainsKey).Select(d => (d, _days[d]));

  public Week<T> With(DayOfWeek day, T? value)
  {
    var days = new Dictionary<DayOfWeek, T>(_days);
    days.Remove(day);
    if (value is { } given)
    {
      days[day] = given;
    }
    return new(days);
  }

  public static Week<T> From(IEnumerable<(DayOfWeek Day, T Value)> days) => days.Aggregate(Empty, (week, d) => week.With(d.Day, d.Value));

  public bool Equals(Week<T>? other) => other is not null && Days.SequenceEqual(other.Days);

  public override bool Equals(object? obj) => Equals(obj as Week<T>);

  public override int GetHashCode() => Days.Aggregate(0, HashCode.Combine);
}
