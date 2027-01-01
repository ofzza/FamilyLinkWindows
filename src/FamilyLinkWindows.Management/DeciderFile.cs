using System.Text.Json;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>What the decider has to remember about one Windows account.</summary>
/// <param name="AccountId">The security identifier.</param>
/// <param name="Day">The day that the used time belongs to. It begins at the hour that the settings or Family Link name.</param>
/// <param name="UsedSeconds">How long the account was in use since then.</param>
/// <param name="LimitReachedAt">When that was as much as the daily limit, as a parent can only lift one that was reached.</param>
/// <param name="IsWelcomed">Whether the child's app was started there before, which shows a first notification then.</param>
internal sealed record AccountMemory(string AccountId, DateOnly Day, double UsedSeconds, DateTimeOffset? LimitReachedAt, bool IsWelcomed)
{
  /// <summary>Nothing is used yet on another day.</summary>
  public ScreenTimeUsage On(DateOnly day) => day == Day ? new(TimeSpan.FromSeconds(UsedSeconds), LimitReachedAt) : new(TimeSpan.Zero);
}

/// <summary>Keeps what the decider has to remember in a file, which a child cannot open.</summary>
internal sealed class DeciderFile(string path)
{
  private const int CurrentVersion = 1;

  private sealed record Saved(int Version, IReadOnlyList<AccountMemory> Accounts);

  /// <returns>What was saved, which is nothing when there is no file yet.</returns>
  /// <exception cref="SettingsException">The file cannot be used.</exception>
  public IReadOnlyList<AccountMemory> Read()
  {
    try
    {
      if (!File.Exists(path))
      {
        return [];
      }
      var saved = JsonSerializer.Deserialize<Saved>(Settings.ReadFile(path), Settings.Format);
      return saved?.Version == CurrentVersion ? saved.Accounts : throw new JsonException("it is from another version of this program.");
    }
    catch (Exception e) when (e is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The used time in {path} cannot be read: {e.Message}", e);
    }
  }

  /// <summary>For <c>--setup</c>, which only shows it.</summary>
  public ScreenTimeUsage Find(string accountId, DateOnly day) => TryFind(accountId)?.On(day) ?? new(TimeSpan.Zero);

  /// <summary>Whether the child's app has run in the account before. Not when that is unknown.</summary>
  public bool IsWelcomed(string accountId) => TryFind(accountId)?.IsWelcomed == true;

  private AccountMemory? TryFind(string accountId)
  {
    try
    {
      return Read().FirstOrDefault(a => a.AccountId.Equals(accountId, StringComparison.OrdinalIgnoreCase));
    }
    catch (SettingsException)
    {
      return null;
    }
  }

  /// <exception cref="SettingsException">The file cannot be written.</exception>
  public void Save(IReadOnlyCollection<AccountMemory> accounts)
  {
    try
    {
      Settings.WriteFile(path, new Saved(CurrentVersion, [.. accounts]));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
      throw new SettingsException($"The used time cannot be saved in {path}: {e.Message}", e);
    }
  }
}
