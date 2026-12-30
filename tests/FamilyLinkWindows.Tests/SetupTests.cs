using FamilyLink.Core;
using FamilyLink.Reader;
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
    public bool Allowed { get; set; } = true;
    public DateTimeOffset? GraceEnd { get; set; }
    public IReadOnlyList<string> Describe(Settings settings) => ["The decider is running."];
    public bool IsAllowed(Settings settings, Assignment assignment) => Allowed;
    public DateTimeOffset? FindGraceEnd(Settings settings) => GraceEnd;
    public ScreenTimeUsage FindUsage(Assignment assignment, DateOnly day) => new(TimeSpan.FromMinutes(45));
    public void SaveForDecider(Settings settings) => test._saved = settings;
  }

  private readonly FakeReader _reader = new();
  private readonly StringWriter _output = new();
  private Settings? _saved;

  private string Output => _output.ToString();

  /// <summary>Answers the questions in turn. After the last answer, the input ends.</summary>
  private async Task<bool> Run(Settings settings, bool canOpenWindow, params string[] answers)
  {
    using var stop = new CancellationTokenSource();
    var setup = new Setup(_reader, new FakeAccounts(), s => _saved = s, canOpenWindow, new FakeTime(At(18), At(19), stop), Zagreb, Zones,
      new StringReader(string.Join('\n', answers)), _output);
    return await setup.RunAsync(settings, TestContext.Current.CancellationToken);
  }

  /// <summary>The same for the installed program, run by the account "parent".</summary>
  private async Task<bool> RunInstalled(FakeInstalled installed, Settings settings, params string[] answers)
  {
    _saved = null;
    _output.GetStringBuilder().Clear();
    using var stop = new CancellationTokenSource();
    var setup = new Setup(_reader, new FakeAccounts(), s => _saved = s, true, new FakeTime(At(18), At(19), stop), Zagreb, Zones,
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
    _reader.Rules["ana-tablet"] = new() { Action = new ParentAction.Lock() };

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

  /// <summary>Neither a new account nor an update may start to lock by itself.</summary>
  [Fact]
  public async Task Locking_IsOnlySwitchedOnAfterAYes()
  {
    await RunInstalled(new(this), Empty, "1", "1", "1", "", "0");
    Assert.False(Assert.Single(_saved!.Assignments).Lock);
    Assert.Contains("kid follows Phone 1 of Ana. Locking is off", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("urgent notifications", Output, StringComparison.Ordinal);

    await RunInstalled(new(this), Empty, "1", "1", "1", "y", "0");
    Assert.True(Assert.Single(_saved!.Assignments).Lock);
    Assert.Contains("kid follows Phone 1 of Ana. Locking is on", Output, StringComparison.Ordinal);
    Assert.Contains("Now sign in as kid once. When Windows asks whether \"Screen time\" may send urgent notifications, allow it", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("right now", Output, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(new[] { 15, 5, 1 }, "kid is warned 15, 5 and 1 minutes before")]
  [InlineData(new[] { 1, 10 }, "kid is warned 10 and 1 minutes before")]
  [InlineData(new[] { 1 }, "kid is warned 1 minute before")]
  [InlineData(new int[0], "kid is not warned before")]
  public async Task Locking_SaysWhenTheChildIsWarned(int[] times, string expected)
  {
    await RunInstalled(new(this), WithAnasPhone with { Timing = new() { WarnMinutesBefore = times } }, "3", "y", "0");

    Assert.Contains(expected, Output, StringComparison.Ordinal);
  }

  [Fact]
  public async Task Locking_CanBeSwitchedLater_AndKeepsEverythingElse()
  {
    await RunInstalled(new(this) { Allowed = false }, WithAnasPhone, "3", "y", "0");
    Assert.Equal([WithAnasPhone.Assignments[0] with { Lock = true }], _saved!.Assignments);
    Assert.Contains("This would lock kid right now.", Output, StringComparison.Ordinal);

    var on = _saved;
    // Another device does not switch it off.
    await RunInstalled(new(this), on, "2", "1", "2", "0");
    Assert.Equal(("ana-tablet", true), (_saved!.Assignments[0].FollowedDevice.Id, _saved.Assignments[0].Lock));

    // Switching it off needs no further question.
    await RunInstalled(new(this), on, "3", "0");
    Assert.Equal(WithAnasPhone.Assignments, _saved!.Assignments);
  }

  /// <summary>Otherwise the only administrator of a PC could be locked out.</summary>
  [Fact]
  public async Task WhoeverRunsSetup_CannotBeLocked()
  {
    // Add "parent", which is an administrator, and then try to switch locking on.
    await RunInstalled(new(this), Empty, "2", "y", "1", "1", "3", "0");

    Assert.False(Assert.Single(_saved!.Assignments).Lock);
    Assert.Contains("You are using parent yourself, so it cannot be locked.", Output, StringComparison.Ordinal);
  }

  /// <summary>Nothing is locked then.</summary>
  [Fact]
  public async Task ByHand_LockingIsNotMentioned()
  {
    await Run("1", "1", "1", "0");

    Assert.DoesNotContain("Locking", Output, StringComparison.OrdinalIgnoreCase);
    Assert.DoesNotContain("more time", Output, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(20, "15m", 20, 15)]
  [InlineData(20, "", 44, 0)]
  // It has ended already, so it counts from now.
  [InlineData(17, "1h 30m", 19, 30)]
  public async Task MoreTime_CountsFromTheEnd_OrFromNow(int end, string answer, int hour, int minute)
  {
    var installed = new FakeInstalled(this) { GraceEnd = At(end) };

    await RunInstalled(installed, WithAnasPhone, "5", "soon", answer, "", "0");

    Assert.Equal(At(0).AddHours(hour).AddMinutes(minute), _saved!.GracePeriod.ExtendedUntil);
    Assert.Contains("Enter minutes, hours or both, up to 8760 hours.", Output, StringComparison.Ordinal);

    await RunInstalled(installed, WithAnasPhone, "5", "15m", "n", "0");
    Assert.Null(_saved);
  }

  [Fact]
  public async Task MoreTime_IsOnlyOfferedDuringOrAfterAGracePeriod()
  {
    await RunInstalled(new(this), WithAnasPhone, "0");

    Assert.DoesNotContain("Allow more time", Output, StringComparison.Ordinal);
  }

  /// <summary>That is when it is needed most, and the parent may not want to sign in now.</summary>
  [Theory]
  [InlineData(ReadProblem.SignedOut)]
  [InlineData(ReadProblem.BrowserFailed)]
  public async Task WhenFamilyLinkCannotBeRead_MoreTimeAndLockingCanStillBeChanged(ReadProblem problem)
  {
    _reader.Problem = new(problem, "It does not work.");
    string[] noSignIn = problem == ReadProblem.SignedOut ? ["n"] : [];

    // Remove, locking, more time.
    Assert.True(await RunInstalled(new(this) { GraceEnd = At(17) }, WithAnasPhone, [.. noSignIn, "3", "2h", "y", "1", "y", "0"]));

    Assert.Equal(At(20), _saved!.GracePeriod.ExtendedUntil);
    Assert.True(_saved.Assignments[0].Lock);
    Assert.DoesNotContain("Add a Windows account", Output, StringComparison.Ordinal);
    Assert.DoesNotContain("Change whom", Output, StringComparison.Ordinal);

    // Nothing is set up yet, so there is nothing to change either.
    Assert.False(await RunInstalled(new(this), Empty, noSignIn));
  }
}
