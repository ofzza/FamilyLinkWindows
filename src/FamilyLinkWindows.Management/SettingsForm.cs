using System.Globalization;

namespace FamilyLinkWindows;

/// <summary>The settings as a parent types them. An empty field means unlimited, or never.</summary>
/// <param name="TimeZone">The id of the time zone, or <see langword="null"/> while none is confirmed.</param>
/// <param name="OfflineHours">How long the last known rules apply while Family Link cannot be reached.</param>
/// <param name="NeedsParentHours">The same while a parent is needed.</param>
/// <param name="WarnMinutesBefore">When the child is warned, such as <c>15, 5, 1</c>.</param>
/// <param name="PauseAfterMinutes">After how long without a sign of somebody the time stops counting.</param>
internal sealed record SettingsForm(string? TimeZone, string OfflineHours, string NeedsParentHours, string WarnMinutesBefore, string PauseAfterMinutes)
{
  public static SettingsForm From(Settings settings) => new(
    settings.TimeZone,
    Write(settings.GracePeriod.OfflineHours),
    Write(settings.GracePeriod.NeedsParentHours),
    string.Join(", ", settings.Timing.WarnMinutesBefore.Select(m => Write(m))),
    Write(settings.Timing.PauseAfterMinutes));

  /// <exception cref="SettingsException">Something cannot be used. The message names it.</exception>
  public Settings ApplyTo(Settings settings) => settings with
  {
    TimeZone = TimeZone ?? settings.TimeZone,
    GracePeriod = settings.GracePeriod with
    {
      OfflineHours = Read(OfflineHours, 0, GracePeriodSettings.Longest, "The hours without a connection have to be", "unlimited"),
      NeedsParentHours = Read(NeedsParentHours, 0, GracePeriodSettings.Longest, "The hours while a parent is needed have to be", "unlimited"),
    },
    Timing = settings.Timing with { WarnMinutesBefore = ReadWarnings(), PauseAfterMinutes = Read(PauseAfterMinutes, 1, TimingSettings.LongestMinutes, "The minutes until the count pauses have to be", "never") },
  };

  private IReadOnlyList<int> ReadWarnings()
  {
    var minutes = WarnMinutesBefore.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(p => Parse(p, 1, TimingSettings.LongestMinutes)).ToList();
    return minutes.Contains(null) || minutes.Count > TimingSettings.MostWarnings
      ? throw new SettingsException($"The warnings have to be up to {TimingSettings.MostWarnings} numbers from 1 to {TimingSettings.LongestMinutes}, such as 15, 5, 1. Leave the field empty for never.")
      : [.. minutes.OfType<int>().Distinct().OrderDescending()];
  }

  private static int? Read(string text, int least, int most, string subject, string empty) =>
    string.IsNullOrWhiteSpace(text) ? null
      : Parse(text, least, most) ?? throw new SettingsException($"{subject} a whole number from {least} to {most}. Leave the field empty for {empty}.");

  private static int? Parse(string text, int least, int most) =>
    int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= least && number <= most ? number : null;

  private static string Write(int? number) => number?.ToString(CultureInfo.InvariantCulture) ?? "";
}
