using System.Runtime.Versioning;
using System.Security.Principal;

namespace FamilyLinkWindows.Tests;

[SupportedOSPlatform("windows")]
public sealed class WindowsAccountsTests
{
  /// <summary>Compares with what .NET knows, as every PC has other accounts.</summary>
  [Fact]
  public void TheAccountsOfThisPC_AreListed()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
    using var me = WindowsIdentity.GetCurrent();

    var accounts = new WindowsAccounts().List();

    Assert.NotEmpty(accounts);
    Assert.All(accounts, a => Assert.StartsWith("S-1-5-21-", a.Id, StringComparison.Ordinal));
    Assert.Equal(accounts.Count, accounts.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
    // Windows has these on every PC, switched off.
    Assert.DoesNotContain(accounts, a => a.Id.EndsWith("-501", StringComparison.Ordinal) || a.Id.EndsWith("-503", StringComparison.Ordinal));
    if (accounts.SingleOrDefault(a => a.Id == me.User!.Value) is { } own)
    {
      // Without approval, Windows only mentions the group as one that counts for nothing.
      var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
      Assert.Equal(me.Claims.Any(c => c.Value == administrators.Value), own.IsAdministrator);
    }
  }
}
