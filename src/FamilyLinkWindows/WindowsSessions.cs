using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace FamilyLinkWindows;

/// <summary>Asks Windows itself. Only a service with full rights may find out who is signed in, or disconnect somebody else.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsSessions : IWindowsSessions
{
  private const int Active = 0;
  private const int SessionInfoEx = 25;
  private const int SessionInfoLevel1 = 2;
  private const int Locked = 0;

  // Nobody is signed in, or the session has ended since it was listed.
  private const int NoToken = 1008;
  private const int FileNotFound = 2;
  private const int SessionNotFound = 7022;

  public IReadOnlyList<WindowsSession> List()
  {
    // The older WTSEnumerateSessions is refused to a standard user, while this one is not.
    var level = 1;
    if (!WTSEnumerateSessionsExW(0, ref level, 0, out var buffer, out var count))
    {
      throw new Win32Exception();
    }
    try
    {
      var size = Marshal.SizeOf<SessionInfo>();
      return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStructure<SessionInfo>(buffer + (i * size)))
        .Select(s => new WindowsSession(s.Id, s.State == Active && !IsLocked(s.Id), s.State == Active))];
    }
    finally
    {
      WTSFreeMemoryExW(SessionInfoLevel1, buffer, count);
    }
  }

  public string? FindAccount(int session)
  {
    if (!WTSQueryUserToken(session, out var token))
    {
      var error = Marshal.GetLastPInvokeError();
      return error is NoToken or FileNotFound or SessionNotFound ? null : throw new Win32Exception(error);
    }
    try
    {
      using var identity = new WindowsIdentity(token);
      return identity.User?.Value;
    }
    finally
    {
      CloseHandle(token);
    }
  }

  public void Disconnect(int session)
  {
    if (!WTSDisconnectSession(0, session, wait: false))
    {
      throw new Win32Exception();
    }
  }

  /// <summary>When Windows does not say, it counts as in use, as disconnecting a locked session does no harm.</summary>
  private static bool IsLocked(int session)
  {
    if (!WTSQuerySessionInformationW(0, session, SessionInfoEx, out var buffer, out _))
    {
      return false;
    }
    try
    {
      // WTSINFOEXW: the level, padding, the id, the state, and then the flags.
      return Marshal.ReadInt32(buffer) == 1 && Marshal.ReadInt32(buffer, 16) == Locked;
    }
    finally
    {
      WTSFreeMemory(buffer);
    }
  }

  /// <summary>WTS_SESSION_INFO_1W.</summary>
  [StructLayout(LayoutKind.Sequential)]
  private struct SessionInfo
  {
    public int Environment, State, Id;
    public IntPtr Name, Host, User, Domain, Farm;
  }

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSEnumerateSessionsExW(IntPtr server, ref int level, int filter, out IntPtr sessions, out int count);

  [DllImport("wtsapi32.dll")]
  private static extern bool WTSFreeMemoryExW(int type, IntPtr memory, int count);

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int kind, out IntPtr buffer, out int bytes);

  [DllImport("wtsapi32.dll")]
  private static extern void WTSFreeMemory(IntPtr memory);

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSQueryUserToken(int session, out IntPtr token);

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSDisconnectSession(IntPtr server, int session, bool wait);

  [DllImport("kernel32.dll")]
  private static extern bool CloseHandle(IntPtr handle);
}
