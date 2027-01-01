using System.Globalization;
using System.Text.RegularExpressions;

namespace FamilyLinkWindows;

/// <summary>Understands how a parent writes an amount of time.</summary>
internal static partial class TimeInput
{
  public static readonly TimeSpan Longest = TimeSpan.FromHours(GracePeriodSettings.Longest);

  /// <param name="text">Such as <c>15m</c>, <c>2h</c> or <c>1h 30m</c>. A number alone means minutes.</param>
  /// <param name="longest">The most that makes sense, or <see langword="null"/> for <see cref="Longest"/>.</param>
  /// <param name="isNoneAllowed">Whether no time at all makes sense too, such as <c>0m</c>.</param>
  /// <returns>At least a minute, or <see langword="null"/> when it is something else.</returns>
  public static TimeSpan? Parse(string text, TimeSpan? longest = null, bool isNoneAllowed = false)
  {
    var match = Amount().Match(text.Trim());
    if (!match.Success || string.IsNullOrWhiteSpace(text))
    {
      return null;
    }
    int Number(string group) => match.Groups[group] is { Success: true } found ? int.Parse(found.Value, CultureInfo.InvariantCulture) : 0;
    var amount = TimeSpan.FromHours(Number("hours")) + TimeSpan.FromMinutes(Number("minutes"));
    return amount >= (isNoneAllowed ? TimeSpan.Zero : TimeSpan.FromMinutes(1)) && amount <= (longest ?? Longest) ? amount : null;
  }

  /// <summary>The same the other way round, such as <c>1h 30m</c>.</summary>
  public static string Write(TimeSpan amount)
  {
    var (hours, minutes) = ((int)amount.TotalHours, amount.Minutes);
    return string.Create(CultureInfo.InvariantCulture, $"{(hours > 0 ? $"{hours}h" : "")}{(hours > 0 && minutes > 0 ? " " : "")}{(minutes > 0 || hours == 0 ? $"{minutes}m" : "")}");
  }

  [GeneratedRegex("^(?:(?<hours>[0-9]{1,6}) ?h(?:ours?)?)? ?(?:(?<minutes>[0-9]{1,6}) ?(?:m(?:in(?:ute)?s?)?)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex Amount();
}
