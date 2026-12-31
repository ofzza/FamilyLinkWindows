using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace FamilyLinkWindows;

/// <param name="Id">The security identifier, which stays the same when the account is renamed.</param>
/// <param name="Name">The name that Windows uses for the account.</param>
/// <param name="FullName">The name that people see, if it has one.</param>
/// <param name="IsAdministrator">Whether it can change everything on the PC, this program included.</param>
internal sealed record WindowsAccount(string Id, string Name, string? FullName, bool IsAdministrator);

internal interface IWindowsAccounts
{
  /// <summary>The accounts of this PC that somebody can sign in to.</summary>
  IReadOnlyList<WindowsAccount> List();
}

/// <summary>Asks Windows itself. Reading this needs no administrator rights.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAccounts : IWindowsAccounts
{
  private const int NormalAccounts = 2;
  private const int Disabled = 2;
  private const int Everything = -1;

  /// <summary>The user of the reader is left out, as no child can use it.</summary>
  public IReadOnlyList<WindowsAccount> List() =>
    [.. ReadAll().Where(u => !u.IsDisabled && !(u.Comment == WindowsReaderUser.Mark && IsReader(u.Account.Name))).Select(u => u.Account)
      .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)];

  /// <returns>The account with its description, also when it is switched off, or <see langword="null"/> when there is none.</returns>
  public static (WindowsAccount Account, string? Comment)? Find(string name) =>
    ReadAll().Where(u => u.Account.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(u => ((WindowsAccount, string?)?)(u.Account, u.Comment)).FirstOrDefault();

  internal static bool IsDisabled(string name) => ReadAll().Any(u => u.IsDisabled && u.Account.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

  private static bool IsReader(string name) => name.Equals(ReaderAccount.UserName, StringComparison.OrdinalIgnoreCase);

  private static List<(WindowsAccount Account, string? Comment, bool IsDisabled)> ReadAll()
  {
    var administrators = Administrators();
    return [.. Read<UserInfo>((out IntPtr buffer, out int count) => NetUserEnum(null, 20, NormalAccounts, out buffer, Everything, out count, out _, IntPtr.Zero))
      .Select(u =>
      {
        var id = ((SecurityIdentifier)new NTAccount(Environment.MachineName, u.Name).Translate(typeof(SecurityIdentifier))).Value;
        return (new WindowsAccount(id, u.Name, string.IsNullOrWhiteSpace(u.FullName) ? null : u.FullName, administrators.Contains(id)), u.Comment, (u.Flags & Disabled) != 0);
      })];
  }

  private static HashSet<string> Administrators()
  {
    // The group has another name in every language of Windows.
    var group = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Translate(typeof(NTAccount)).Value.Split('\\')[^1];
    return [.. Read<GroupMember>((out IntPtr buffer, out int count) => NetLocalGroupGetMembers(null, group, 0, out buffer, Everything, out count, out _, IntPtr.Zero), m => m.Sid)];
  }

  private delegate int Query(out IntPtr buffer, out int count);

  private static List<T> Read<T>(Query query) where T : struct => Read<T, T>(query, item => item);

  private static List<string> Read<T>(Query query, Func<T, IntPtr> sid) where T : struct =>
    Read<T, string>(query, item => new SecurityIdentifier(sid(item)).Value);

  /// <summary>Everything has to be copied before the buffer is freed, as the items point into it.</summary>
  private static List<TResult> Read<T, TResult>(Query query, Func<T, TResult> copy) where T : struct
  {
    var error = query(out var buffer, out var count);
    try
    {
      return error == 0
        ? [.. Enumerable.Range(0, count).Select(i => copy(Marshal.PtrToStructure<T>(buffer + i * Marshal.SizeOf<T>())))]
        : throw new Win32Exception(error);
    }
    finally
    {
      _ = NetApiBufferFree(buffer);
    }
  }

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  private struct UserInfo
  {
    public string Name;
    public string? FullName;
    public string? Comment;
    public int Flags;
    public int RelativeId;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct GroupMember
  {
    public IntPtr Sid;
  }

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetUserEnum(string? server, int level, int filter, out IntPtr buffer, int size, out int count, out int total, IntPtr resume);

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetLocalGroupGetMembers(string? server, string group, int level, out IntPtr buffer, int size, out int count, out int total, IntPtr resume);

  [DllImport("netapi32.dll", ExactSpelling = true)]
  private static extern int NetApiBufferFree(IntPtr buffer);
}
