using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class SetupTests
{
  private sealed class FakeAccounts : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() =>
    [
      new("S-1-5-21-1-1-1-1001", "kid", "Ana Example", IsAdministrator: false),
      new("S-1-5-21-1-1-1-1000", "parent", null, IsAdministrator: true),
    ];
  }

  private sealed class FakeInstalled(SetupTests test) : IInstalledProgram
  {
    public static readonly ChildState Free = new(true, null, null, null, null);
    public static readonly ChildState Locked = new(false, null, LockReason.Bedtime, null, null);

    /// <summary>What would apply if the rules were enabled.</summary>
    public Func<Assignment, ChildState> State { get; set; } = _ => Free;
    public bool HasRunBefore { get; set; } = true;
    public DateTimeOffset? GraceEnd { get; set; }
    public IReadOnlyList<string> Describe(Settings settings) => ["The decider is running."];
    public ChildState FindState(Settings settings, Assignment assignment) => State(assignment);
    public bool IsWelcomed(Assignment assignment) => HasRunBefore;
    public DateTimeOffset? FindGraceEnd(Settings settings) => GraceEnd;
    public ScreenTimeUsage FindUsage(Assignment assignment, DateOnly day) => new(TimeSpan.FromMinutes(45));
    public Settings ChangeForDecider(Func<Settings, Settings> change) => test.Change(change);
  }

  private readonly FakeReader _reader = new();
  private readonly StringWriter _output = new();
  private Settings? _saved;

  /// <summary>What is in the file, which something else can change meanwhile.</summary>
  private Settings _current = new();

  private Settings Change(Func<Settings, Settings> change) => _current = _saved = change(_current);

  private string Output => _output.ToString();

  /// <summary>Answers the questions in turn. After the last answer, the input ends.</summary>
  private async Task<bool> Run(Settings settings, bool canOpenWindow, params string[] answers)
  {
    using var stop = new CancellationTokenSource();
    _current = settings;
    var setup = new Setup(_reader, new FakeAccounts(), Change, canOpenWindow, new FakeTime(At(18), At(19), stop), Zagreb, Zones,
      new StringReader(string.Join('\n', answers)), _output);
    return await setup.RunAsync(settings, TestContext.Current.CancellationToken);
  }

  /// <summary>The same for the installed program, run by the account "parent".</summary>
  private async Task<bool> RunInstalled(FakeInstalled installed, Settings settings, params string[] answers)
  {
    _saved = null;
    _output.GetStringBuilder().Clear();
    using var stop = new CancellationTokenSource();
    _current = settings;
    var setup = new Setup(_reader, new FakeAccounts(), Change, true, new FakeTime(At(18), At(19), stop), Zagreb, Zones,
      new StringReader(string.Join('\n', answers)), _output, installed, "s-1-5-21-1-1-1-1000");
    return await setup.RunAsync(settings, TestContext.Current.CancellationToken);
  }

  private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.CreateCustomTimeZone("Asia/Tokyo", TimeSpan.FromHours(9), "(UTC+09:00) Osaka, Sapporo, Tokyo", null);
  private static readonly TimeZoneInfo[] Zones = [Zagreb, Tokyo, .. Enumerable.Range(1, 21).Select(i => TimeZoneInfo.CreateCustomTimeZone($"Zone {i}", TimeSpan.FromMinutes(i), $"Somewhere {i}", null))];

  /// <summary>The time zone is confirmed already, except in the tests about it.</summary>
  private static Settings Empty => new() { TimeZone = Zagreb.Id };

  private Task<bool> Run(params string[] answers) => Run(Empty, canOpenWindow: true, answers);

  private static Settings WithAnasPhone => Empty with { ReadEveryMinutes = 7, Assignments = [AnasPhone with { Enforce = new() { SchoolTime = true } }] };

  [Fact]
  public async Task TheFirstTime_ItAsksForAccountChildAndDevice_AndShowsWhatApplies()
  {
    _reader.Rules["ana-tablet"] = new() { Action = new ParentAction.Lock(At(12)) };

    Assert.True(await Run("1", "1", "2", "0"));

    Assert.Equal([new(new("S-1-5-21-1-1-1-1001", "kid"), new("child-ana", "Ana"), new("ana-tablet", "Tablet 2"))], _saved!.Assignments);
    Assert.Contains("  1  kid (Ana Example)", Output, StringComparison.Ordinal);
    Assert.Contains("18:00  kid follows Tablet 2: would lock: locked by a parent", Output, StringComparison.Ordinal);
    Assert.Contains("kid follows Tablet 2 of Ana", Output, StringComparison.Ordinal);
    Assert.Empty(_reader.SignIns);
  }

  /// <summary>Two accounts can belong to the same child, and have almost the same name.</summary>
  [Fact]
  public async Task ChildrenWithSimilarNames_AreToldApartByTheirAddress()
  {
    _reader.Children = [FakeReader.Ana with { Email = "ana@example.com" }, FakeReader.Ivo];

    await Run("1", "0", "0");

    Assert.Contains("  1  Ana (ana@example.com)", Output, StringComparison.Ordinal);
    Assert.Contains("  2  Ivo" + Environment.NewLine, Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task WithoutASignIn_ItOpensTheWindow_AndContinuesAfterwards()
  {
    _reader.Problem = new(ReadProblem.SignedOut, "Nobody has signed in to Google yet.");
    _reader.OnSignIn = () => _reader.Problem = null;

    Assert.True(await Run("", "1", "2", "1", "0"));

    Assert.Equal([false], _reader.SignIns);
    Assert.Equal("Ivo", Assert.Single(_saved!.Assignments).Child.Name);
  }

  /// <summary>Closing the window too early happens easily.</summary>
  [Fact]
  public async Task ASignInThatDidNotWork_CanBeRepeated()
  {
    _reader.Problem = new(ReadProblem.SignedOut, "The Google sign-in has expired.");

    Assert.False(await Run("y", "y", "n"));

    Assert.Equal([false, false], _reader.SignIns);
    Assert.Null(_saved);
  }

  [Fact]
  public async Task WhereNoWindowCanBeOpened_ItSaysToSignInAtThePC()
  {
    _reader.Problem = new(ReadProblem.SignedOut, "The Google sign-in has expired.");

    Assert.False(await Run(Empty, canOpenWindow: false));

    Assert.Contains("Run --setup at the PC itself.", Output, StringComparison.Ordinal);
    Assert.Empty(_reader.SignIns);
  }

  [Fact]
  public async Task WithoutAWindow_EverythingElseWorks()
  {
    Assert.True(await Run(Empty, canOpenWindow: false, "1", "1", "1", "0"));
    Assert.Single(_saved!.Assignments);
  }

  /// <summary>Signing in again would not help.</summary>
  [Theory]
  [InlineData(ReadProblem.Unreachable)]
  [InlineData(ReadProblem.NotUnderstood)]
  [InlineData(ReadProblem.BrowserFailed)]
  public async Task AnotherProblem_EndsIt(ReadProblem problem)
  {
    _reader.Problem = new(problem, "Something is wrong.");

    Assert.False(await Run());

    Assert.Contains("Something is wrong.", Output, StringComparison.Ordinal);
    Assert.Empty(_reader.SignIns);
  }

  [Fact]
  public async Task AnAccountWithoutChildren_CanBeReplacedByAnother()
  {
    _reader.Children = [];
    _reader.OnSignIn = () => _reader.Children = [FakeReader.Ivo];

    Assert.True(await Run("y", "1", "1", "1", "0"));

    Assert.Equal([true], _reader.SignIns);
  }

  [Fact]
  public async Task AnAdministrator_IsOnlyUsedAfterAWarning()
  {
    Assert.False(await Run("2", "", "0"));
    Assert.Null(_saved);
    Assert.Contains("Warning: parent is an administrator", Output, StringComparison.Ordinal);

    Assert.True(await Run("2", "y", "1", "1", "0"));
    Assert.Equal("parent", Assert.Single(_saved!.Assignments).Account.Name);
  }

  [Fact]
  public async Task AStandardAccount_GetsNoWarning()
  {
    await Run("1", "1", "1", "0");

    Assert.DoesNotContain("Warning", Output, StringComparison.Ordinal);
  }

  /// <summary>What the parent has changed in the file has to survive.</summary>
  [Fact]
  public async Task AnotherDevice_CanBeChosen_WithoutLosingTheOtherSettings()
  {
    Assert.True(await Run(WithAnasPhone, canOpenWindow: true, "2", "2", "1", "0"));

    var changed = Assert.Single(_saved!.Assignments);
    Assert.Equal(("kid", "Ivo", "Phone 3"), (changed.Account.Name, changed.Child.Name, changed.FollowedDevice.Name));
    Assert.True(changed.Enforce.SchoolTime);
    Assert.Equal(7, _saved.ReadEveryMinutes);
  }

  [Fact]
  public async Task AnAccount_IsOnlyRemovedAfterAYes()
  {
    Assert.True(await Run(WithAnasPhone, canOpenWindow: true, "3", "", "0"));
    Assert.Null(_saved);

    Assert.False(await Run(WithAnasPhone, canOpenWindow: true, "3", "y", "0"));
    Assert.Empty(_saved!.Assignments);
  }

  [Fact]
  public async Task AnAccountThatIsSetUp_IsNotOfferedAgain()
  {
    await Run(WithAnasPhone, canOpenWindow: true, "1", "0", "0");

    Assert.DoesNotContain("  1  kid", Output, StringComparison.Ordinal);
    Assert.Contains("  1  parent, an administrator", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnotherGoogleAccount_StartsOver()
  {
    _reader.OnSignIn = () => _reader.Children = [FakeReader.Ivo];

    // Sign in again, then add an account: Ivo is now the only child.
    Assert.True(await Run(WithAnasPhone, canOpenWindow: true, "5", "y", "1", "1", "y", "1", "1", "0"));

    Assert.Equal([true], _reader.SignIns);
    Assert.Equal(["Ana", "Ivo"], _saved!.Assignments.Select(a => a.Child.Name));
  }

  [Fact]
  public async Task AChildWithoutDevices_CannotBeFollowed()
  {
    _reader.Children = [FakeReader.Ana with { Devices = [] }];

    Assert.False(await Run("1", "1", "0"));

    Assert.Contains("Ana has no device in Family Link", Output, StringComparison.Ordinal);
    Assert.Null(_saved);
  }

  /// <summary>The choice is right, and Google may only be busy.</summary>
  [Fact]
  public async Task WhenTheRulesCannotBeRead_TheChoiceIsStillSaved()
  {
    _reader.Problem = new(ReadProblem.Unreachable, "Family Link does not answer.");
    _reader.ProblemOnlyFor = "child-ana";

    Assert.True(await Run("1", "1", "1", "0"));

    Assert.Single(_saved!.Assignments);
    Assert.Contains("the rules were never read. Family Link does not answer.", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AWrongAnswer_IsAskedAgain()
  {
    Assert.True(await Run("", "kid", "-1", "9", "1", "1", "1", "0"));
    Assert.Equal(4, Output.Split("Enter a number from 0 to 2.").Length - 1);
  }

  /// <summary>Ctrl+Z, or a terminal that is closed.</summary>
  [Fact]
  public async Task WhenTheInputEnds_WhatWasSavedStays()
  {
    Assert.True(await Run("1", "1", "1"));
    Assert.Single(_saved!.Assignments);
    Assert.False(await Run("1"));
  }

  /// <summary>Also asked when everything else was set up with an earlier version.</summary>
  [Fact]
  public async Task TheTimeZone_IsAskedFirst_AndOnlyOnce()
  {
    Assert.True(await Run(WithAnasPhone with { TimeZone = null }, canOpenWindow: true, "", "0"));

    Assert.Equal(Zagreb.Id, _saved!.TimeZone);
    Assert.Single(_saved.Assignments);
    Assert.Contains($"Windows uses {Zagreb.DisplayName} now.", Output, StringComparison.Ordinal);

    _output.GetStringBuilder().Clear();
    await Run(_saved, canOpenWindow: true, "0");
    Assert.DoesNotContain("Is that right?", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AnotherTimeZone_IsFoundByACity()
  {
    Assert.True(await Run(WithAnasPhone with { TimeZone = null }, canOpenWindow: true, "n", "", "somewhere", "nowhere", "tokyo", "1", "0"));

    Assert.Equal("Asia/Tokyo", _saved!.TimeZone);
    Assert.Contains("No time zone has that in its name.", Output, StringComparison.Ordinal);
    Assert.Equal(2, Output.Split("Too many time zones").Length - 1);
  }

  [Fact]
  public async Task TheTimeZone_CanBeChangedLater()
  {
    Assert.True(await Run(WithAnasPhone, canOpenWindow: true, "4", "n", "tokyo", "0", "n", "tokyo", "1", "0"));

    Assert.Equal("Asia/Tokyo", _saved!.TimeZone);
    Assert.Contains($"Time zone: {Zagreb.DisplayName}", Output, StringComparison.Ordinal);
  }

  private static Settings Enabled(ExtraTime? extra = null) => WithAnasPhone with { Assignments = [WithAnasPhone.Assignments[0] with { Enabled = true, ExtraTime = extra }] };

  /// <summary>Neither a new account nor an update may start to lock by itself.</summary>
  [Fact]
  public async Task ANewAccount_IsOnlyEnabledAfterAYes()
  {
    await RunInstalled(new(this) { HasRunBefore = false }, Empty, "1", "1", "1", "", "0");
    Assert.False(Assert.Single(_saved!.Assignments).Enabled);
    Assert.Contains("kid follows Phone 1 of Ana. The screen time rules are disabled", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("urgent notifications", Output, StringComparison.Ordinal);

    await RunInstalled(new(this) { HasRunBefore = false }, Empty, "1", "1", "1", "y", "0");
    Assert.True(Assert.Single(_saved!.Assignments).Enabled);
    Assert.Contains("kid follows Phone 1 of Ana. The screen time rules are enabled", Output, StringComparison.Ordinal);
    Assert.Contains("Now sign in as kid once. When Windows asks whether \"Screen time\" may send urgent notifications, allow it", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("right now", Output, StringComparison.Ordinal);

    // Also when it was set up here before, and then removed.
    await RunInstalled(new(this), Empty, "1", "1", "1", "", "0");
    Assert.False(Assert.Single(_saved!.Assignments).Enabled);
  }

  [Theory]
  [InlineData(new[] { 15, 5, 1 }, "kid is warned 15, 5 and 1 minutes before")]
  [InlineData(new[] { 1, 10 }, "kid is warned 10 and 1 minutes before")]
  [InlineData(new[] { 1 }, "kid is warned 1 minute before")]
  [InlineData(new int[0], "kid is not warned before")]
  public async Task TheFirstTimeTheRulesAreEnabled_ItSaysWhenTheChildIsWarned(int[] times, string expected)
  {
    await RunInstalled(new(this) { HasRunBefore = false }, WithAnasPhone with { Timing = new() { WarnMinutesBefore = times } }, "1", "y", "0");

    Assert.Contains(expected, Output, StringComparison.Ordinal);
    Assert.True(_saved!.Assignments[0].Enabled);
  }

  /// <summary>A quick switch: it is the first entry, needs no question, and keeps everything else.</summary>
  [Fact]
  public async Task TheRules_CanBeDisabledAndEnabledAgain_WithoutAQuestion()
  {
    var extra = new ExtraTime(At(17), At(19));
    var enabled = Enabled(extra);

    await RunInstalled(new(this), enabled, "1", "0");
    Assert.Equal([enabled.Assignments[0] with { Enabled = false }], _saved!.Assignments);
    Assert.Contains("  1  Disable the screen time rules for kid", Output, StringComparison.Ordinal);
    Assert.Contains("  1  Enable the screen time rules for kid", Output, StringComparison.Ordinal);

    await RunInstalled(new(this), _saved, "1", "0");
    Assert.Equal(enabled.Assignments, _saved!.Assignments);
    Assert.DoesNotContain("[y/N]", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("sign-in screen", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task EnablingThatWouldLockNow_NeedsAYes()
  {
    await RunInstalled(new(this) { State = _ => FakeInstalled.Locked }, WithAnasPhone, "1", "", "0");
    Assert.Null(_saved);
    Assert.Contains("This would lock kid right now.", Output, StringComparison.Ordinal);

    await RunInstalled(new(this) { State = _ => FakeInstalled.Locked }, WithAnasPhone, "1", "y", "0");
    Assert.True(_saved!.Assignments[0].Enabled);
  }

  /// <summary>Another device does not switch it off.</summary>
  [Fact]
  public async Task ChangingTheDevice_KeepsTheRulesEnabled()
  {
    await RunInstalled(new(this), Enabled(), "3", "1", "2", "0");

    Assert.Equal(("ana-tablet", true), (_saved!.Assignments[0].FollowedDevice.Id, _saved.Assignments[0].Enabled));
  }

  /// <summary>It is added to the next lock, or counts from now when it is locked already. The clock says 18:00.</summary>
  [Theory]
  [InlineData(21, "15m", 21, 15)]
  [InlineData(21, "", 21, 30)]
  [InlineData(21, "24h", 45, 0)]
  [InlineData(null, "1h 30m", 19, 30)]
  public async Task ExtraTime_IsAddedToTheNextLock_OrToNow(int? locksAt, string answer, int hour, int minute)
  {
    var installed = new FakeInstalled(this) { State = a => a.ExtraTime is { } extra ? new(true, extra.Until, LockReason.Bedtime, null, null) { ExtraEnds = extra.Until } : locksAt is { } at ? new(true, At(at), LockReason.Bedtime, null, null) : FakeInstalled.Locked };
    var until = At(0).AddHours(hour).AddMinutes(minute);

    await RunInstalled(installed, Enabled(), "1", "soon", "24h 1m", answer, "", "0");

    Assert.Equal([Enabled(new(At(18), until)).Assignments[0]], _saved!.Assignments);
    Assert.Contains("  1  Give kid extra time", Output, StringComparison.Ordinal);
    Assert.Contains(locksAt is null ? "kid is locked. What you enter counts from now." : "So far, kid can use the PC until 21:00. What you enter is added to that.", Output, StringComparison.Ordinal);
    Assert.Equal(2, Output.Split("Enter minutes, hours or both, up to 24 hours. For longer, disable the screen time rules.").Length - 1);
    Assert.Contains($"Let kid use the PC until {DecisionText.Clock(until, At(18), Zagreb)}? [Y/n]", Output, StringComparison.Ordinal);

    await RunInstalled(installed, Enabled(), "1", "15m", "n", "0");
    Assert.Null(_saved);
  }

  [Fact]
  public async Task MoreExtraTime_IsAddedToItsEnd()
  {
    var installed = new FakeInstalled(this) { State = a => new(true, a.ExtraTime!.Until, LockReason.Bedtime, null, null) { ExtraEnds = a.ExtraTime.Until } };

    await RunInstalled(installed, Enabled(new(At(17), At(22))), "1", "30m", "", "1", "15m", "", "0");

    Assert.Equal(new(At(18), At(22, 45)), _saved!.Assignments[0].ExtraTime);
    Assert.Contains("  1  Give kid more extra time", Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ExtraTime_CanBeEnded_WithAQuestionWhenThatLocks()
  {
    var given = Enabled(new(At(17), At(22)));
    ChildState Running(ChildState without, Assignment a) => a.ExtraTime is null ? without : new(true, At(22), LockReason.Bedtime, null, null) { ExtraEnds = At(22) };

    await RunInstalled(new(this) { State = a => Running(FakeInstalled.Locked, a) }, given, "2", "", "0");
    Assert.Null(_saved);
    Assert.Contains("  2  End the extra time of kid", Output, StringComparison.Ordinal);
    Assert.Contains("This locks kid right now.", Output, StringComparison.Ordinal);

    await RunInstalled(new(this) { State = a => Running(FakeInstalled.Locked, a) }, given, "2", "y", "0");
    Assert.Equal(Enabled().Assignments, _saved!.Assignments);

    await RunInstalled(new(this) { State = a => Running(FakeInstalled.Free, a) }, given, "2", "0");
    Assert.Equal(Enabled().Assignments, _saved!.Assignments);
    Assert.DoesNotContain("right now", Output, StringComparison.Ordinal);
  }

  /// <summary>There is nothing to put off then. At 18:00, a day later is the last that counts.</summary>
  [Theory]
  [InlineData(true, 18, 0, true)]
  [InlineData(true, 18, 1, false)]
  [InlineData(true, null, 0, false)]
  [InlineData(false, 18, 0, false)]
  public async Task ExtraTime_IsOnlyOfferedWhenSomethingLocksWithinADay(bool enabled, int? hour, int minute, bool expected)
  {
    var state = hour is { } h ? new ChildState(true, At(h, minute, day: 26), LockReason.Bedtime, null, null) : FakeInstalled.Free;

    await RunInstalled(new(this) { State = _ => state }, enabled ? Enabled() : WithAnasPhone, "0");

    Assert.Equal(expected, Output.Contains("extra time", StringComparison.Ordinal));
  }

  /// <summary>Somebody can unlock the device in Family Link while the menu is open.</summary>
  [Fact]
  public async Task WhenNothingLocksAnymore_NoExtraTimeIsSaved()
  {
    var looks = 0;

    await RunInstalled(new(this) { State = _ => looks++ == 0 ? FakeInstalled.Locked : FakeInstalled.Free }, Enabled(), "1", "0");

    Assert.Null(_saved);
    Assert.Contains("Nothing locks kid within the next 24 hours anymore.", Output, StringComparison.Ordinal);
  }

  /// <summary>Otherwise the only administrator of a PC could be locked out.</summary>
  [Fact]
  public async Task WhoeverRunsSetup_CannotBeLocked()
  {
    // Add "parent", which is an administrator, and then try to enable the rules.
    await RunInstalled(new(this), Empty, "2", "y", "1", "1", "1", "0");

    Assert.False(Assert.Single(_saved!.Assignments).Enabled);
    Assert.Contains("You are using parent yourself, so the rules cannot be enabled for it.", Output, StringComparison.Ordinal);
  }

  /// <summary>Nothing is locked then.</summary>
  [Fact]
  public async Task ByHand_NeitherTheSwitchNorExtraTimeIsOffered()
  {
    await Run("1", "1", "1", "0");

    Assert.DoesNotContain("the screen time rules", Output, StringComparison.OrdinalIgnoreCase);
    Assert.DoesNotContain("extra time", Output, StringComparison.OrdinalIgnoreCase);
    Assert.DoesNotContain("longer", Output, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(20, "15m", 20, 15)]
  [InlineData(20, "", 44, 0)]
  // It has ended already, so it counts from now.
  [InlineData(17, "1h 30m", 19, 30)]
  public async Task KeepingTheRulesLonger_CountsFromTheEnd_OrFromNow(int end, string answer, int hour, int minute)
  {
    var installed = new FakeInstalled(this) { GraceEnd = At(end) };

    await RunInstalled(installed, WithAnasPhone, "2", "soon", answer, "", "0");

    Assert.Equal(At(0).AddHours(hour).AddMinutes(minute), _saved!.GracePeriod.ExtendedUntil);
    Assert.Contains("Enter minutes, hours or both, up to 8760 hours.", Output, StringComparison.Ordinal);

    await RunInstalled(installed, WithAnasPhone, "2", "15m", "n", "0");
    Assert.Null(_saved);
  }

  [Fact]
  public async Task KeepingTheRulesLonger_IsOnlyOfferedDuringOrAfterAGracePeriod()
  {
    await RunInstalled(new(this), WithAnasPhone, "0");

    Assert.DoesNotContain("Keep the last known rules", Output, StringComparison.Ordinal);
  }

  /// <summary>That is when it is needed most, and the parent may not want to sign in now.</summary>
  [Theory]
  [InlineData(ReadProblem.SignedOut)]
  [InlineData(ReadProblem.BrowserFailed)]
  public async Task WhenFamilyLinkCannotBeRead_WhatConcernsThePC_CanStillBeChanged(ReadProblem problem)
  {
    _reader.Problem = new(problem, "It does not work.");
    string[] noSignIn = problem == ReadProblem.SignedOut ? ["n"] : [];
    var installed = new FakeInstalled(this) { GraceEnd = At(17), State = _ => FakeInstalled.Locked };

    // Enable the rules, keep the last known ones longer, and give extra time.
    Assert.True(await RunInstalled(installed, WithAnasPhone, [.. noSignIn, "1", "y", "3", "2h", "y", "1", "1h", "y", "0"]));

    Assert.Equal(At(20), _saved!.GracePeriod.ExtendedUntil);
    Assert.True(_saved.Assignments[0].Enabled);
    Assert.Equal(new(At(18), At(19)), _saved.Assignments[0].ExtraTime);
    Assert.DoesNotContain("Add a Windows account", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("Change whom", Output, StringComparison.Ordinal);

    // Nothing is set up yet, so there is nothing to change either.
    Assert.False(await RunInstalled(new(this), Empty, noSignIn));
  }

  /// <summary>The other accounts than those of children. Choosing one changes it.</summary>
  [Fact]
  public async Task AParent_ChoosesWhoGetsTheParentsApp()
  {
    var last = "9";
    await RunInstalled(new(this), WithAnasPhone, "99", "0");
    foreach (var line in Output.Split(Environment.NewLine).Where(l => l.Contains("Choose who gets the parent's app", StringComparison.Ordinal)))
    {
      last = line.Trim().Split(' ')[0];
    }

    await RunInstalled(new(this), WithAnasPhone, last, "1", "0", "0");
    Assert.Equal("parent", Assert.Single(_saved!.Parents!).Name);
    Assert.Contains("  1  parent, an administrator: does not get it", Output, StringComparison.Ordinal);
    Assert.Contains("  1  parent, an administrator: gets it", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("kid (Ana Example): does not get it", Output, StringComparison.Ordinal);

    await RunInstalled(new(this), _saved, last, "1", "0", "0");
    Assert.Empty(_saved!.Parents!);
  }

  /// <summary>The parent's app can change something while the menu is open.</summary>
  [Fact]
  public async Task WhatSomethingElseHasChanged_Stays()
  {
    _reader.OnList = () => _current = _current with { ReadEveryMinutes = 33 };

    await RunInstalled(new(this), WithAnasPhone with { Assignments = [AnasPhone with { Enabled = false }] }, "1", "0");

    Assert.True(_saved!.Assignments[0].Enabled);
    Assert.Equal(33, _saved.ReadEveryMinutes);
  }
}
