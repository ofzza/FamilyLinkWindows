using System.Globalization;
using System.Text.RegularExpressions;

namespace FamilyLinkWindows;

/// <summary>Understands how a parent writes an amount of time.</summary>
internal static partial class TimeInput
{
  public static readonly TimeSpan Longest = TimeSpan.FromHours(GracePeriodSettings.Longest);

  /// <param name="text">Such as <c>15m</c>, <c>2h</c> or <c>1h 30m</c>. A number alone means minutes.</param>
  /// <param name="longest">The most that makes sense, or <see langword="null"/> for <see cref="Longest"/>.</param>
  /// <returns>At least a minute, or <see langword="null"/> when it is something else.</returns>
  public static TimeSpan? Parse(string text, TimeSpan? longest = null)
  {
    var match = Amount().Match(text.Trim());
    if (!match.Success)
    {
      return null;
    }
    int Number(string group) => match.Groups[group] is { Success: true } found ? int.Parse(found.Value, CultureInfo.InvariantCulture) : 0;
    var amount = TimeSpan.FromHours(Number("hours")) + TimeSpan.FromMinutes(Number("minutes"));
    return amount >= TimeSpan.FromMinutes(1) && amount <= (longest ?? Longest) ? amount : null;
  }

  [GeneratedRegex("^(?:(?<hours>[0-9]{1,6}) ?h(?:ours?)?)? ?(?:(?<minutes>[0-9]{1,6}) ?(?:m(?:in(?:ute)?s?)?)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
  private static partial Regex Amount();
}
