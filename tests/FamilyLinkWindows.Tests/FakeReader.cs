using FamilyLink.Core;
using FamilyLink.Reader;

namespace FamilyLinkWindows.Tests;

/// <summary>Stands in for Family Link, and for the window to sign in with.</summary>
internal sealed class FakeReader : IFamilyLinkReader
{
  public static readonly Child Ana = new("child-ana", "Ana", [new("ana-phone", "Phone 1"), new("ana-tablet", "Tablet 2")]);
  public static readonly Child Ivo = new("child-ivo", "Ivo", [new("ivo-phone", "Phone 3")]);

  public IReadOnlyList<Child> Children { get; set; } = [Ana, Ivo];
  public Dictionary<string, ScreenTimeRules> Rules { get; } = new() { ["ana-phone"] = new(), ["ana-tablet"] = new(), ["ivo-phone"] = new() };

  /// <summary>What goes wrong, for everything or for one child.</summary>
  public FamilyLinkException? Problem { get; set; }
  public string? ProblemOnlyFor { get; set; }

  /// <summary>What happens while the window is open.</summary>
  public Action OnSignIn { get; set; } = () => { };
  public List<bool> SignIns { get; } = [];
  /// <summary>What happens before a read, by its time.</summary>
  public Action<DateTimeOffset> OnRead { get; set; } = _ => { };
  public List<string> Reads { get; } = [];

  public Action OnList { get; set; } = () => { };

  public Task<IReadOnlyList<Child>> ListChildrenAsync(CancellationToken cancellationToken = default)
  {
    OnList();
    return Problem is { } problem && ProblemOnlyFor is null ? throw problem : Task.FromResult(Children);
  }

  public Task<IReadOnlyDictionary<string, ScreenTimeRules>> ReadRulesAsync(string childId, DateTimeOffset now, TimeZoneInfo timeZone, CancellationToken cancellationToken = default)
  {
    Reads.Add(childId);
    OnRead(now);
    return Problem is { } problem && (ProblemOnlyFor ?? childId) == childId
      ? throw problem
      : Task.FromResult<IReadOnlyDictionary<string, ScreenTimeRules>>(Rules);
  }

  public Task SignInAsync(bool startOver, CancellationToken cancellationToken = default)
  {
    SignIns.Add(startOver);
    OnSignIn();
    return Task.CompletedTask;
  }

  public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
