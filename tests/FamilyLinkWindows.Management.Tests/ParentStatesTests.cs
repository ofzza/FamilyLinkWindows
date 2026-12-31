using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

public sealed class ParentStatesTests
{
  private static readonly Settings Both = new() { TimeZone = Zagreb.Id, Assignments = [AnasPhone with { Enabled = true }, IvosPhone] };
  private static readonly ChildState Free = new(true, null, null, null, null);

  private static RulesReport Report(ReadFailure? general = null, ReadFailure? ana = null, ReadFailure? ivo = null, bool isKnown = true)
  {
    static KnownEntry Known(Assignment a, ReadFailure? failure) =>
      new(a.Account.Id, a.Child.Id, a.FollowedDevice.Id, failure is null ? new(new(), At(17, 55)) : new KnownRules(new(), At(17)).Failed(At(17, 55), failure.NeedsParent));
    static FailedEntry[] Failed(Assignment a, ReadFailure? failure) => failure is null ? [] : [new(a.Account.Id, a.Child.Id, a.FollowedDevice.Id, failure)];
    return new(At(17, 55).ToUniversalTime(), general, isKnown ? [Known(AnasPhone, ana), Known(IvosPhone, ivo)] : [], [.. Failed(AnasPhone, ana), .. Failed(IvosPhone, ivo)]);
  }

  private static ParentState Create(RulesReport? report, bool isSilent = false, Settings? settings = null) => ParentStates.Create(settings ?? Both, report, isSilent, Zagreb, _ => Free);

  private static readonly ReadFailure SignedOut = new(ReadProblem.SignedOut, "The Google sign-in has expired.");
  private static readonly ReadFailure Offline = new(ReadProblem.Unreachable, "Family Link cannot be reached.");

  [Fact]
  public void EveryAccount_IsThere_WithWhomItFollows()
  {
    var state = Create(Report());

    Assert.Equal([new(AnasPhone.Account.Id, "kid", "Ana", "Phone 1", true, true, Free), new(IvosPhone.Account.Id, "ivo", "Ivo", "Phone 3", false, true, Free)], state.Accounts);
    Assert.Null(state.Problem);
    // In the time zone of the rules, whatever Windows uses.
    Assert.Equal((At(17, 55), TimeSpan.FromHours(1)), (state.ReadAt, state.ReadAt!.Value.Offset));
  }

  [Fact]
  public void WithoutAReport_NothingIsWrongYet()
  {
    var state = Create(null);

    Assert.Null(state.ReadAt);
    Assert.Null(state.Problem);
    Assert.False(state.Accounts[0].HasRules);
    Assert.Equal(ParentStates.Silent, Create(null, isSilent: true).Problem);
  }

  /// <summary>There is only room for one, and signing in is what helps most.</summary>
  [Fact]
  public void OfSeveralProblems_TheOneThatAParentCanSolve_IsShown()
  {
    Assert.Equal(new("Family Link cannot be reached.", NeedsParent: false, NeedsSignIn: false), Create(Report(ana: Offline, ivo: Offline)).Problem);
    Assert.Equal(new("Family Link does not list Phone 3 of Ivo any more. Choose another device.", NeedsParent: true, NeedsSignIn: false), Create(Report(ana: Offline, ivo: ReadFailure.DeviceIsGone)).Problem);
    Assert.Equal(new("The Google sign-in has expired.", NeedsParent: true, NeedsSignIn: true), Create(Report(ana: ReadFailure.DeviceIsGone, ivo: SignedOut)).Problem);
  }

  [Fact]
  public void AProblemWithTheFamilyAlone_DoesNotMatter_WhileTheRulesCanBeRead()
  {
    Assert.Null(Create(Report(general: new(ReadProblem.NotUnderstood, "The family is not understood."))).Problem);
    // Right after installing, or before the first read of a new account.
    Assert.True(Create(Report(general: SignedOut, isKnown: false), settings: new()).Problem!.NeedsSignIn);
    Assert.True(Create(Report(general: SignedOut, isKnown: false)).Problem!.NeedsSignIn);
  }

  /// <summary>Another assignment can be gone since the last read.</summary>
  [Fact]
  public void AnAccountThatIsNotSetUpAnyMore_CausesNoProblem() =>
    Assert.Null(Create(Report(ivo: SignedOut), settings: Both.Remove(IvosPhone.Account.Id)).Problem);

  [Fact]
  public void ExtraTime_IsAddedToTheNextLock_OrToNow()
  {
    var soon = new ChildState(true, At(21), LockReason.Bedtime, null, null);
    var locked = new ChildState(false, null, LockReason.Bedtime, null, null);

    Assert.Equal(new(At(18), At(21, 30)), ParentActions.PlanExtraTime(soon, TimeSpan.FromMinutes(30), At(18)));
    Assert.Equal(new(At(22), At(22, 30)), ParentActions.PlanExtraTime(locked, TimeSpan.FromMinutes(30), At(22)));
    Assert.True(ParentActions.CanPutOff(locked, At(18)));
    Assert.True(ParentActions.CanPutOff(soon, At(18)));
    Assert.False(ParentActions.CanPutOff(soon with { LocksAt = At(21, day: 27) }, At(18)));
    Assert.False(ParentActions.CanPutOff(Free, At(18)));
  }

  [Fact]
  public void AGracePeriod_GetsLongerFromItsEnd_OrFromNow()
  {
    Assert.Equal(At(21), ParentActions.PlanGraceEnd(At(20), TimeSpan.FromHours(1), At(18)));
    Assert.Equal(At(19), ParentActions.PlanGraceEnd(At(12), TimeSpan.FromHours(1), At(18)));
  }
}
