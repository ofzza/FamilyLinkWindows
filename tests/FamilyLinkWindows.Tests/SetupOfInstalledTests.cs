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
    var minute = 51;
    // As the real one: it rests before the first sign-in, and reads afterwards.
    windows.OnStart = () =>
    {
      var settings = Settings.Load(data.SettingsFile);
      if (settings.UseFamilyLink)
      {
        new FamilyFile(data.FamilyFile).Save([FakeReader.Ana, FakeReader.Ivo]);
      }
      var at = At(17, ++minute);
      new LastRules(data.LastRulesFile).Save(settings.Assignments.Where(a => a.Follows is not null).ToDictionary(a => a, _ => new KnownRules(Weekly, at)), new(at, null, new Dictionary<Assignment, ReadFailure>()));
    };
    windows.OnStart();
    async Task<string> Ask(params string[] answers)
    {
      var output = new StringWriter();
      var pc = new ThisPc(CanOpenWindow: true, Zagreb, [Zagreb], [BrowserKind.Edge], "S-1-5-21-1-1-1-1000");
      var setup = new Setup(_ => reader, new OneAccount(), reader.Change, reader.SignOut, pc, new FakeTime(At(18), At(19), stop), new(new StringReader(string.Join('\n', answers)), output), reader);
      Assert.True(await setup.RunAsync(Settings.Load(data.SettingsFile), TestContext.Current.CancellationToken));
      return output.ToString();
    }

    // The time zone, the account, its bedtime, and enabling it. The reader has nothing to do with that.
    var first = await Ask("y", "1", "2", "daily 21:00-07:00", "0", "y", "0");
    Assert.Empty(windows.Steps);
    var kid = Assert.Single(Settings.Load(data.SettingsFile).Assignments);
    Assert.Equal((Zagreb.Id, "daily 21:00-07:00", true), (Settings.Load(data.SettingsFile).TimeZone, kid.OnPc(RuleKind.Bedtime), kid.Enabled));
    Assert.Contains("  Now for kid: allowed until 21:00, then bedtime until 07:00.", first, StringComparison.Ordinal);
    Assert.Contains("  Family Link is not used.", first, StringComparison.Ordinal);
    Assert.Contains("  The decider is running.", first, StringComparison.Ordinal);

    // Its menu, following a device, the sign-in, Ana, her phone, and everything from there.
    var second = await Ask("1", "7", "y", "1", "1", "y", "0", "0");
    Assert.Contains("window", windows.Steps);
    kid = Assert.Single(Settings.Load(data.SettingsFile).Assignments);
    Assert.Equal(("ana-phone", true), (kid.Follows!.Device.Id, kid.FamilyLinkActions));
    Assert.Contains("18:00  kid follows Phone 1: allowed until 21:30, then bedtime until 07:00.", second, StringComparison.Ordinal);
    Assert.Contains("  The last read at 2026-12-25 17:", second, StringComparison.Ordinal);

    // Family Link, ending its use, and keeping the bedtime from there.
    Directory.CreateDirectory(data.BrowserProfile(BrowserKind.Edge));
    var third = await Ask("4", "2", "y", "y", "0");
    kid = Assert.Single(Settings.Load(data.SettingsFile).Assignments);
    Assert.Equal(("daily 21:30-07:00", "daily 08:00-13:00", null), (kid.OnPc(RuleKind.Bedtime), kid.OnPc(RuleKind.SchoolTime), kid.Follows));
    Assert.Equal((false, false, false), (Settings.Load(data.SettingsFile).UseFamilyLink, Directory.Exists(data.BrowserProfile(BrowserKind.Edge)), File.Exists(data.FamilyFile)));
    Assert.Contains("the Google sign-in is deleted", third, StringComparison.Ordinal);
    Assert.Equal("start", windows.Steps[^1]);
  }

  private sealed class OneAccount : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() => [new("S-1-5-21-1-1-1-1001", "kid", null, IsAdministrator: false)];
  }
}
