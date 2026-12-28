using System.ComponentModel;

namespace FamilyLinkWindows.Tests;

/// <summary>Stands in for the sessions of Windows. Nobody is ever really disconnected in a test.</summary>
internal sealed class FakeSessions : IWindowsSessions
{
  /// <summary>Who uses each session, by its number.</summary>
  public Dictionary<int, string?> InUse { get; } = [];

  /// <summary>The same for sessions that show their lock screen, and for those that are not shown.</summary>
  public Dictionary<int, string?> Locked { get; } = [];
  public Dictionary<int, string?> Background { get; } = [];

  public List<int> Disconnected { get; } = [];
  public Win32Exception? ListFails { get; set; }
  public Dictionary<int, Win32Exception> Fails { get; } = [];
  public bool HasNoEffect { get; set; }

  public IReadOnlyList<WindowsSession> List() => ListFails is not null ? throw ListFails :
  [
    new(0, IsInUse: false, IsShown: false),
    .. InUse.Keys.Select(id => new WindowsSession(id, IsInUse: true, IsShown: true)),
    .. Locked.Keys.Select(id => new WindowsSession(id, IsInUse: false, IsShown: true)),
    .. Background.Keys.Select(id => new WindowsSession(id, IsInUse: false, IsShown: false)),
  ];

  public string? FindAccount(int session) => InUse.GetValueOrDefault(session) ?? Locked.GetValueOrDefault(session) ?? Background.GetValueOrDefault(session);

  public void Disconnect(int session)
  {
    Disconnected.Add(session);
    if (Fails.TryGetValue(session, out var e))
    {
      throw e;
    }
    if (!HasNoEffect)
    {
      InUse.Remove(session);
    }
  }
}
