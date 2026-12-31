using System.Text.Json;

namespace FamilyLinkWindows.Tests;

/// <summary>What a release needs, and what would otherwise only be noticed once there is a tag for it.</summary>
public sealed class ReleaseTests
{
  [Fact]
  public void TheChangelog_HasTheVersion() =>
    Assert.Contains($"\n## {InstallerEntry.Version}\n", Read("CHANGELOG.md"), StringComparison.Ordinal);

  /// <summary>A new library, such as one that another one brings along, is easily forgotten.</summary>
  [Theory]
  [InlineData("FamilyLinkWindows.deps.json")]
  [InlineData("child-app/FamilyLinkWindows.ChildApp.deps.json")]
  [InlineData("parent-app/FamilyLinkWindows.ParentApp.deps.json")]
  public void TheNotices_NameEveryPartFromOthers(string list)
  {
    var known = Read("THIRD-PARTY-NOTICES.txt").Split('\n').Where(l => l.StartsWith("| `", StringComparison.Ordinal)).Select(l => l.Split('`')[1]).ToList();
    using var parts = JsonDocument.Parse(Read(list));
    var others = parts.RootElement.GetProperty("libraries").EnumerateObject()
      .Where(l => l.Value.GetProperty("type").GetString() != "project")
      .Select(l => l.Name.Split('/')[0].Replace("runtimepack.", "", StringComparison.Ordinal))
      .ToList();
    Assert.NotEmpty(others);
    Assert.All(others, o => Assert.Contains(known, k => k.EndsWith('*') ? o.StartsWith(k[..^1], StringComparison.Ordinal) : o == k));
  }

  [Fact]
  public void TheProgram_HasItsLicence() => Assert.StartsWith("MIT License", Read("LICENSE.txt"), StringComparison.Ordinal);

  private static string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
}
