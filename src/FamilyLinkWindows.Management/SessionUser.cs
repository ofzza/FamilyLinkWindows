using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace FamilyLinkWindows;

/// <summary>
/// Who sits at the PC. That is not always who runs this program: a parent with a standard account approves with the
/// password of an administrator, and the program then runs as that one.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class SessionUser
{
  private const int CurrentSession = -1;
  private const int UserName = 5;
  private const int DomainName = 7;

  /// <returns>The account that is signed in where this runs, or <see langword="null"/> when nobody is, such as over SSH.</returns>
  public static Named? Find()
  {
    if (Read(UserName) is not { Length: > 0 } name)
    {
      return null;
    }
    try
    {
      return new(((SecurityIdentifier)new NTAccount(Read(DomainName) ?? Environment.MachineName, name).Translate(typeof(SecurityIdentifier))).Value, name);
    }
    catch (Exception e) when (e is IdentityNotMappedException or System.ComponentModel.Win32Exception)
    {
      return null;
    }
  }

  /// <summary>The security identifier of whoever is at the PC, or else of whoever runs this.</summary>
  public static string? FindId()
  {
    if (Find() is { } user)
    {
      return user.Id;
    }
    using var identity = WindowsIdentity.GetCurrent();
    return identity.User?.Value;
  }

  private static string? Read(int kind)
  {
    if (!WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, kind, out var buffer, out _))
    {
      return null;
    }
    try
    {
      return Marshal.PtrToStringUni(buffer);
    }
    finally
    {
      WTSFreeMemory(buffer);
    }
  }

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int kind, out IntPtr buffer, out int bytes);

  [DllImport("wtsapi32.dll")]
  private static extern void WTSFreeMemory(IntPtr memory);
}
