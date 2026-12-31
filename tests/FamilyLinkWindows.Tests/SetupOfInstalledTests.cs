using FamilyLink.Core;
using FamilyLink.Reader;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>The questions of <c>--setup</c> together with the real files of the installed reader.</summary>
public sealed class SetupOfInstalledTests : IDisposable
{
  private readonly string _root = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;

  public void Dispose() => Directory.Delete(_root, recursive: true);

  /// <summary>All questions of <c>--setup</c>, from an empty installation on.</summary>
  [Fact]
  public async Task Setup_WorksFromStartToEnd()
  {
    var data = DataDirectory.OfReader(Directory.CreateDirectory(Path.Combine(_root, "main")).FullName, Directory.CreateDirectory(Path.Combine(_root, "shared")).FullName);
    using var stop = new CancellationTokenSource();
    var windows = new FakeWindows { User = new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false), IsRunning = true };
    var reader = new InstalledReader(data, windows, windows, new FakeTime(At(18), At(20), stop));
    void Report(int minute, ReadFailure? failure) => new LastRules(data.LastRulesFile).Save(
      new Dictionary<Assignment, KnownRules> { [AnasPhone] = new(new(), At(17, minute)) }, new(At(17, minute), failure, new Dictionary<Assignment, ReadFailure>()));
    Report(51, new(ReadProblem.SignedOut, "Nobody has signed in to Google yet."));
    var minute = 51;
    windows.OnStart = () =>
    {
      new FamilyFile(data.FamilyFile).Save([FakeReader.Ana, FakeReader.Ivo]);
      Report(++minute, null);
    };
    var output = new StringWriter();
    var accounts = new OneAccount();
    var setup = new Setup(reader, accounts, reader.Change, canOpenWindow: true, new FakeTime(At(18), At(19), stop), Zagreb, [Zagreb],
      new StringReader("y\ny\n1\n1\n1\n\n0"), output, reader);

    Assert.True(await setup.RunAsync(new(), TestContext.Current.CancellationToken));

    var saved = Settings.Load(data.SettingsFile);
    Assert.Equal(Zagreb.Id, saved.TimeZone);
    Assert.Equal("ana-phone", Assert.Single(saved.Assignments).FollowedDevice.Id);
    Assert.Contains("18:00  kid follows Phone 1: allowed, and nothing is planned.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  Now for kid: allowed, and nothing is planned.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  The decider is running.", output.ToString(), StringComparison.Ordinal);
    Assert.Contains("  The last read at 2026-12-25 17:", output.ToString(), StringComparison.Ordinal);
  }

  private sealed class OneAccount : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() => [new("S-1-5-21-1-1-1-1001", "kid", null, IsAdministrator: false)];
  }
}
