using System.Runtime.Versioning;
using System.Security.Principal;

namespace FamilyLinkWindows.Tests;

[SupportedOSPlatform("windows")]
public sealed class SessionUserTests
{
  /// <summary>It only looks. Somebody is always known, as whoever runs this counts when nobody is at the PC.</summary>
  [Fact]
  public void WhoeverIsAtThePC_IsFound()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");

    Assert.True(new SecurityIdentifier(SessionUser.FindId()!).IsAccountSid());
    if (SessionUser.Find() is { } user)
    {
      Assert.Equal(SessionUser.FindId(), user.Id);
      Assert.NotEmpty(user.Name);
    }
  }
}
