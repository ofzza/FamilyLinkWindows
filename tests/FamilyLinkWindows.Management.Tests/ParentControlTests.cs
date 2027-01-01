using FamilyLink.Core;
using FamilyLink.Reader;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>What the window for changes does, with the real files. The clock says 18:00.</summary>
public sealed class ParentControlTests : IDisposable
{
  private static readonly string Kid = AnasPhone.Account.Id;
  private static readonly WindowsAccount Parent = new("S-1-5-21-1-1-1-1000", "parent", null, IsAdministrator: true);

  private sealed class FakeAccounts : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() => [new(Kid, "kid", null, false), new(IvosPhone.Account.Id, "ivo", null, false), Parent];
  }

  private readonly string _root = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeWindows _windows = new() { User = new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false), IsRunning = true };
  private readonly CancellationTokenSource _stop = new();
  private readonly DataDirectory _data;
  private readonly ParentControl _control;

  public ParentControlTests()
  {
    _data = DataDirectory.OfReader(_root, _root);
    var time = new FakeTime(At(18), At(20), _stop);
    _control = new(_data, new InstalledReader(_data, _windows, _windows, time), new FakeAccounts(), time, Parent.Id.ToLowerInvariant());
    new Settings { TimeZone = Zagreb.Id, UseFamilyLink = true, Assignments = [AnasPhone with { Enabled = true }] }.Save(_data.SettingsFile);
    new DeciderFile(_data.DeciderFile).Save([new(Kid, default, 0, null, true)]);
    Report(Weekly);
  }

  public void Dispose()
  {
    _stop.Dispose();
    Directory.Delete(_root, recursive: true);
  }

  private void Report(ScreenTimeRules rules, ReadFailure? failure = null)
  {
    new FamilyFile(_data.FamilyFile).Save([FakeReader.Ana, FakeReader.Ivo]);
    var known = new KnownRules(rules, At(17, 55));
    new LastRules(_data.LastRulesFile).Save(
      new Dictionary<Assignment, KnownRules> { [AnasPhone] = failure is null ? known : known.Failed(At(17, 56), failure.NeedsParent) },
      new(At(17, 56), null, failure is null ? new Dictionary<Assignment, ReadFailure>() : new() { [AnasPhone] = failure }));
  }

  private Settings Saved => Settings.Load(_data.SettingsFile);
  private Assignment SavedKid => Saved.Find(Kid)!;
  private static readonly ScreenTimeRules Lock = new() { Action = new ParentAction.Lock(At(12)) };

  [Fact]
  public void TheState_IsTheOneOfTheDecider()
  {
    var state = _control.FindState();

    Assert.Equal((At(21, 30), true, true), (state.Accounts[0].State.LocksAt, state.Accounts[0].IsEnabled, state.Accounts[0].HasRules));
    Assert.Equal((At(17, 56), null), (state.ReadAt, state.Problem));

    _windows.IsRunning = false;
    Assert.StartsWith("The reader is not running.", _control.FindState().Problem!.Text, StringComparison.Ordinal);
  }

  [Fact]
  public void ExtraTime_IsGiven_AndTheReaderIsLeftAlone()
  {
    Assert.Equal(At(22), _control.FindExtraTimeEnd(Kid, TimeSpan.FromMinutes(30)));
    Assert.True(_control.GiveExtraTime(Kid, TimeSpan.FromMinutes(30)));
    Assert.Equal(new(At(18), At(22)), SavedKid.ExtraTime);
    // Again, while it runs.
    Assert.True(_control.GiveExtraTime(Kid, TimeSpan.FromMinutes(30)));
    Assert.Equal(At(22, 30), SavedKid.ExtraTime!.Until);
    Assert.Null(_control.FindObjectionToEndExtraTime(Kid));
    _control.EndExtraTime(Kid);

    Assert.Null(SavedKid.ExtraTime);
    Assert.Empty(_windows.Steps);
  }

  [Fact]
  public void EndingExtraTime_AsksWhenThatLocks()
  {
    Report(Lock);
    Assert.True(_control.GiveExtraTime(Kid, TimeSpan.FromHours(1)));
    Assert.True(_control.FindState().Accounts[0].State.IsAllowed);

    Assert.Equal(new(false, "This locks kid right now. End the extra time?"), _control.FindObjectionToEndExtraTime(Kid));
  }

  [Fact]
  public void WithNothingToPutOff_NoExtraTimeIsGiven()
  {
    Report(new());
    Assert.Null(_control.FindExtraTimeEnd(Kid, TimeSpan.FromHours(1)));
    Assert.False(_control.GiveExtraTime(Kid, TimeSpan.FromHours(1)));

    Report(Lock);
    _control.SetEnabled(Kid, false);
    Assert.False(_control.GiveExtraTime(Kid, TimeSpan.FromHours(1)));
    Assert.Null(SavedKid.ExtraTime);
  }

  [Fact]
  public void EnablingTheRules_OnlyAsksWhenThereIsSomethingToSay()
  {
    _control.SetEnabled(Kid, false);
    Assert.False(SavedKid.Enabled);
    Assert.Null(_control.FindObjectionToEnable(Kid));

    Report(Lock);
    Assert.Equal("This locks kid right now.\n\nEnable the screen time rules for kid?", _control.FindObjectionToEnable(Kid)!.Text);
    new DeciderFile(_data.DeciderFile).Save([]);
    Assert.Contains("may send urgent notifications", _control.FindObjectionToEnable(Kid)!.Text, StringComparison.Ordinal);
    Assert.False(_control.FindObjectionToEnable(Kid)!.IsRefused);

    _control.SetEnabled(Kid, true);
    Assert.True(SavedKid.Enabled);
  }

  /// <summary>The only administrator of a PC would be locked out.</summary>
  [Fact]
  public void TheRules_CannotBeEnabledForWhoeverIsAtThePC()
  {
    new Settings { TimeZone = Zagreb.Id, UseFamilyLink = true, Assignments = [AnasPhone with { Account = new(Parent.Id, Parent.Name) }] }.Save(_data.SettingsFile);

    Assert.True(_control.FindObjectionToEnable(Parent.Id)!.IsRefused);
    Assert.Throws<SettingsException>(() => _control.SetEnabled(Parent.Id, true));
    Assert.False(Saved.Assignments[0].Enabled);
  }

  /// <summary>The reader has to know whom to read, so it starts again.</summary>
  [Fact]
  public void Accounts_CanBeAddedChangedAndRemoved()
  {
    Assert.Equal(["ivo", "parent"], _control.FindFreeAccounts().Select(a => a.Name));
    Assert.NotNull(ParentControl.FindObjectionToAdd(Parent));
    var ivo = _control.FindFreeAccounts()[0];
    Assert.Null(ParentControl.FindObjectionToAdd(ivo));

    _control.Add(ivo, IvosPhone.Follows!, usesEverything: true, Zagreb);
    Assert.Equal(IvosPhone.WithSource(RuleKind.SchoolTime, Source.FamilyLink), Saved.Assignments[1]);
    var tablet = new Followed(new("child-ana", "Ana"), new("ana-tablet", "Tablet 2"));
    _control.Follow(ivo.Id, tablet, usesEverything: false);
    Assert.Equal((tablet, Source.FamilyLink), (Saved.Assignments[1].Follows!, Saved.Assignments[1].Bedtime.Source));
    _control.Remove(ivo.Id);
    Assert.Equal("kid", Assert.Single(Saved.Assignments).Account.Name);

    Assert.Equal(Enumerable.Repeat(new[] { "stop", "start" }, 3).SelectMany(s => s), _windows.Steps);
    // What was read before says nothing about the new settings.
    Assert.Equal("Family Link was not read yet.", FamilyLinkWindows.Messages.ParentTexts.Reading(_control.FindState(), At(18)));
  }

  [Fact]
  public void TheLastKnownRules_CanApplyForLonger()
  {
    Assert.Null(_control.FindGraceEnd());
    Report(Weekly, new(ReadProblem.SignedOut, "The Google sign-in has expired."));
    Assert.Equal(At(17, 56, day: 26), _control.FindGraceEnd());

    _control.KeepRulesLonger(TimeSpan.FromHours(2));

    Assert.Equal(At(19, 56, day: 26), _control.FindGraceEnd());
    Assert.True(_control.FindState().Problem!.NeedsSignIn);
    Assert.Empty(_windows.Steps);
  }

  [Fact]
  public void BeforeAnythingIsSetUp_ItWorksToo()
  {
    File.Delete(_data.SettingsFile);
    File.Delete(_data.LastRulesFile);
    File.Delete(_data.FamilyFile);

    Assert.Empty(_control.FindState().Accounts);
    Assert.Null(_control.FindChildren());
    Assert.Null(_control.FindGraceEnd());
    _control.SetParent(Parent, true);
    Assert.Equal([(false, "kid"), (false, "ivo"), (true, "parent")], _control.FindParents().Select(p => (p.IsParent, p.Account.Name)));
  }

  /// <summary>A parent can install it from the account of a child, which then loses the app again.</summary>
  [Fact]
  public void WhenNobodyGetsTheApp_ItIsKnown()
  {
    var ivo = _control.FindFreeAccounts()[0];
    Assert.True(_control.HasNoParent);
    _control.SetParent(ivo, true);
    Assert.False(_control.HasNoParent);
    _control.Add(ivo, IvosPhone.Follows!, usesEverything: false, Zagreb);
    Assert.True(_control.HasNoParent);
  }

  [Fact]
  public void TheForm_OnlyStartsTheReaderAgain_ForAnotherTimeZone()
  {
    var form = SettingsForm.From(Saved);
    Assert.Equal(new(Zagreb.Id, "24", "24", "15, 5, 1", "5", "06:00"), form);

    _control.Save(form with { OfflineHours = " 48 ", NeedsParentHours = "", WarnMinutesBefore = "1;10 30,10", PauseAfterMinutes = "" });
    Assert.Equal((48, null, null), (Saved.GracePeriod.OfflineHours, Saved.GracePeriod.NeedsParentHours, Saved.Timing.PauseAfterMinutes));
    Assert.Equal([30, 10, 1], Saved.Timing.WarnMinutesBefore);
    _control.Save(form with { OfflineHours = "none", WarnMinutesBefore = "None", DayBegins = "4:30" });
    Assert.Equal((null, new(4, 30)), (Saved.GracePeriod.OfflineHours, Saved.DayBegins));
    Assert.Empty(Saved.Timing.WarnMinutesBefore);
    // A form without that field leaves it alone.
    _control.Save(form with { DayBegins = null });
    Assert.Equal(new(4, 30), Saved.DayBegins);
    Assert.Empty(_windows.Steps);

    _control.Save(form with { TimeZone = "UTC" });
    Assert.Equal("UTC", Saved.TimeZone);
    Assert.Equal(["stop", "start"], _windows.Steps);
  }

  [Theory]
  [InlineData("24", "24", "15", "5", "The time at which a day begins", "morning")]
  [InlineData("24", "24", "15", "5", "The time at which a day begins", "24:00")]
  [InlineData("x", "24", "15", "5", "The hours without a connection")]
  [InlineData("24", "-1", "15", "5", "The hours while a parent is needed")]
  [InlineData("24", "9000", "15", "5", "The hours while a parent is needed")]
  [InlineData("24", "24", "15, soon", "5", "The warnings")]
  [InlineData("24", "24", "0", "5", "The warnings")]
  [InlineData("24", "24", "1 2 3 4 5 6 7 8 9 10 11", "5", "The warnings")]
  [InlineData("24", "24", "15", "0", "The minutes until the count pauses")]
  [InlineData("24", "24", "15", "1.5", "The minutes until the count pauses")]
  public void AFormThatCannotBeUsed_NamesTheField_AndChangesNothing(string offline, string needsParent, string warnings, string pause, string expected, string? dayBegins = null)
  {
    var before = File.ReadAllText(_data.SettingsFile);

    var problem = Assert.Throws<SettingsException>(() => _control.Save(new(Zagreb.Id, offline, needsParent, warnings, pause, dayBegins)));

    Assert.StartsWith(expected, problem.Message, StringComparison.Ordinal);
    Assert.Equal(before, File.ReadAllText(_data.SettingsFile));
  }

  /// <summary>It is only asked once. Another device must not change where the rules come from.</summary>
  [Fact]
  public void WhetherToUseEverything_IsOnlyAsked_WhenNothingComesFromFamilyLink()
  {
    Assert.Null(_control.FindQuestionToFollow(Kid));
    Settings.Change(_data.SettingsFile, s => s with { Assignments = [OnPc] });

    var question = _control.FindQuestionToFollow(Kid)!;

    Assert.False(question.IsRefused);
    Assert.All(["bedtime", "school time", "daily limit", "bonus time"], part => Assert.Contains(part, question.Text, StringComparison.Ordinal));
  }

  [Fact]
  public async Task SigningIn_AndAnotherBrowser_StartTheReaderAgain()
  {
    await _control.SignInAsync(TestContext.Current.CancellationToken);
    Assert.Equal("start", _windows.Steps[^1]);
    Assert.Contains("window", _windows.Steps);
    Assert.Null(_control.FindChildren());

    _windows.Steps.Clear();
    _control.SetBrowser(BrowserKind.Chrome);
    Assert.Equal(BrowserKind.Chrome, Saved.Browser);
    Assert.Equal(["stop", "start"], _windows.Steps);
  }
}
