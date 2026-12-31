using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace FamilyLinkWindows;

/// <summary>Creates, changes and deletes the real Windows user of the reader.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsReaderUser : IReaderUser
{
  /// <summary>
  /// The description of the user, which marks it as created by this program. It must not change between versions, as only
  /// a user with it is ever changed or deleted.
  /// </summary>
  internal const string Mark = "Runs the browser of FamilyLinkWindows";
  internal const string TaskName = "FamilyLinkWindows clean-up";
  internal const string HiddenUsers = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList";
  private const string Profiles = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
  internal const string EventSource = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\FamilyLinkWindows";

  public ReaderUser? Find() => WindowsAccounts.Find(ReaderAccount.UserName) is { } found
    ? new(found.Account.Id, found.Comment == Mark, found.Account.IsAdministrator)
    : null;

  public void Create(string password)
  {
    // First, as a sign-in screen that is open somewhere, such as behind a remote session, shows a new user at once.
    Hide();
    var user = new NewUser { Name = ReaderAccount.UserName, Password = password, Privilege = StandardUser, Comment = Mark, Flags = NormalUser };
    try
    {
      Check(NetUserAdd(null, 1, ref user, out _), "create the user");
    }
    catch (Win32Exception)
    {
      DoNotHide();
      throw;
    }
    var name = ReaderAccount.UserName;
    // The group has another name in every language of Windows.
    var group = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Translate(typeof(NTAccount)).Value.Split('\\')[^1];
    var error = NetLocalGroupAddMembers(null, group, 3, ref name, 1);
    if (error != AlreadyMember)
    {
      Check(error, "make it a standard user");
    }
  }

  /// <summary>Keeps the user off the sign-in screen.</summary>
  private static void Hide()
  {
    using var hidden = Registry.LocalMachine.CreateSubKey(HiddenUsers);
    hidden.SetValue(ReaderAccount.UserName, 0, RegistryValueKind.DWord);
  }

  private static void DoNotHide()
  {
    using var hidden = Registry.LocalMachine.OpenSubKey(HiddenUsers, writable: true);
    hidden?.DeleteValue(ReaderAccount.UserName, throwOnMissingValue: false);
  }

  public void Enable(string password)
  {
    Hide();
    SetPassword(password);
    SetFlags(NormalUser);
  }

  public void Disable() => SetFlags(NormalUser | Disabled);

  public void SetPassword(string password)
  {
    var information = new UserPassword { Password = password };
    Check(NetUserSetInfo(null, ReaderAccount.UserName, 1003, ref information, out _), "change the password");
  }

  private static void SetFlags(int flags) => Check(NetUserSetInfo(null, ReaderAccount.UserName, 1008, ref flags, out _), "switch the user on or off");

  public void EndProcesses(string id)
  {
    // Not even an administrator may end the programs of another user without this.
    Process.EnterDebugMode();
    // Ending a program can start another one, such as a helper that reports a crash.
    for (var attempt = 0; attempt < 20 && FindProcesses(id) is { Count: > 0 } processes; attempt++)
    {
      foreach (var process in processes)
      {
        using var handle = OpenProcess(Terminate, false, process);
        // It may just have ended by itself.
        if (!handle.IsInvalid)
        {
          _ = TerminateProcess(handle, 1);
        }
      }
      Thread.Sleep(250);
    }
  }

  /// <summary>Asks the service that knows every session, as the processes of other users cannot always be opened.</summary>
  private static List<int> FindProcesses(string id)
  {
    if (!WTSEnumerateProcessesW(0, 0, 1, out var buffer, out var count))
    {
      throw new Win32Exception();
    }
    try
    {
      return [.. Enumerable.Range(0, count)
        .Select(i => Marshal.PtrToStructure<ProcessInformation>(buffer + i * Marshal.SizeOf<ProcessInformation>()))
        .Where(p => p.UserId != 0 && new SecurityIdentifier(p.UserId).Value == id)
        .Select(p => p.ProcessId)];
    }
    finally
    {
      WTSFreeMemory(buffer);
    }
  }

  public bool TryDelete(string id)
  {
    // Loaded means in use. Deleting only the user would leave a folder behind that Windows no longer knows about.
    if (Registry.Users.GetSubKeyNames().Contains(id, StringComparer.OrdinalIgnoreCase))
    {
      return false;
    }
    using (var profile = Registry.LocalMachine.OpenSubKey($@"{Profiles}\{id}"))
    {
      if (profile is not null && !DeleteProfileW(id, null, null))
      {
        return false;
      }
    }
    RemoveRights(id);
    Check(NetUserDel(null, ReaderAccount.UserName), "delete the user");
    DoNotHide();
    return true;
  }

  public void DeleteAtNextStart(string id)
  {
    // The user is gone by then, and nothing else would take this away.
    RemoveRights(id);
    var folder = OpenTasks();
    // 6 creates or replaces it, and 5 runs it as a service account.
    folder.RegisterTask(TaskName, CleanUpTask(id), 6, null, null, 5, null);
  }

  public void DoNotDeleteAtNextStart()
  {
    var folder = OpenTasks();
    try
    {
      folder.DeleteTask(TaskName, 0);
    }
    catch (Exception e) when (e is FileNotFoundException || e.HResult == FileNotFound)
    {
    }
  }

  private static dynamic OpenTasks()
  {
    dynamic tasks = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
    tasks.Connect();
    return tasks.GetFolder(@"\");
  }

  /// <summary>
  /// What Windows runs at its next start. The program itself is gone by then, so it only uses what Windows brings. It
  /// leaves a user alone that is in use again, and stays for another start when something fails.
  /// </summary>
  internal static string CleanUpTask(string id)
  {
    var script = $$"""
      $ErrorActionPreference = 'Stop';
      $user = Get-LocalUser | Where-Object SID -eq '{{id}}';
      if ($user -and -not $user.Enabled -and $user.Description -eq '{{Mark}}') {
        Get-CimInstance Win32_UserProfile | Where-Object SID -eq '{{id}}' | Remove-CimInstance;
        Remove-LocalUser -SID '{{id}}';
        Remove-ItemProperty 'HKLM:\{{HiddenUsers}}' -Name '{{ReaderAccount.UserName}}' -ErrorAction SilentlyContinue;
      };
      Unregister-ScheduledTask -TaskName '{{TaskName}}' -Confirm:$false
      """.ReplaceLineEndings(" ");
    var program = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    return $"""
      <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
        <RegistrationInfo><Description>Deletes what the uninstalled FamilyLinkWindows has left, and then itself.</Description></RegistrationInfo>
        <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>
        <Principals><Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
        <Settings>
          <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
          <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
          <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
        </Settings>
        <Actions Context="Author"><Exec>
          <Command>{SecurityElement.Escape(program)}</Command>
          <Arguments>{SecurityElement.Escape($"-NoProfile -NonInteractive -Command \"{script}\"")}</Arguments>
        </Exec></Actions>
      </Task>
      """;
  }

  /// <summary>
  /// Written directly, with the texts that Windows itself brings. .NET would name a file of this program instead, which the
  /// Event Viewer keeps in use, so that updates could fail.
  /// </summary>
  public void AddEventSource()
  {
    using var source = Registry.LocalMachine.CreateSubKey(EventSource);
    source.SetValue("EventMessageFile", @"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\EventLogMessages.dll", RegistryValueKind.ExpandString);
    source.SetValue("TypesSupported", 7, RegistryValueKind.DWord);
  }

  public void RemoveEventSource() => Registry.LocalMachine.DeleteSubKeyTree(EventSource, throwOnMissingSubKey: false);

  /// <summary>Takes away what the library has granted, which was to log on as a service.</summary>
  private static void RemoveRights(string id)
  {
    var identifier = new SecurityIdentifier(id);
    var bytes = new byte[identifier.BinaryLength];
    identifier.GetBinaryForm(bytes, 0);
    var attributes = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>() };
    Check(LsaNtStatusToWinError(LsaOpenPolicy(0, ref attributes, ViewCreateAndLookUp, out var policy)), "open the rights of users");
    try
    {
      var error = LsaNtStatusToWinError(LsaRemoveAccountRights(policy, bytes, true, 0, 0));
      if (error != FileMissing)
      {
        Check(error, "take away the rights of the user");
      }
    }
    finally
    {
      _ = LsaClose(policy);
    }
  }

  private static void Check(int error, string what)
  {
    if (error != 0)
    {
      throw new Win32Exception(error, $"Windows could not {what}: {new Win32Exception(error).Message} (code {error})");
    }
  }

  private const int StandardUser = 1;
  /// <summary>An ordinary user with a password that never expires. Windows demands the first of the three.</summary>
  private const int NormalUser = 0x1 | 0x200 | 0x10000;
  private const int Disabled = 0x2;
  private const int AlreadyMember = 1378;
  private const int FileMissing = 2;
  private const int FileNotFound = unchecked((int)0x80070002);
  private const uint Terminate = 1;
  private const uint ViewCreateAndLookUp = 0x811;

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  private struct NewUser
  {
    public string Name;
    public string Password;
    public int PasswordAge;
    public int Privilege;
    public string? HomeDirectory;
    public string? Comment;
    public int Flags;
    public string? ScriptPath;
  }

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  private struct UserPassword
  {
    public string Password;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct ProcessInformation
  {
    public int SessionId;
    public int ProcessId;
    public nint Name;
    public nint UserId;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct ObjectAttributes
  {
    public int Length;
    public nint Root;
    public nint Name;
    public uint Attributes;
    public nint Descriptor;
    public nint Quality;
  }

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetUserAdd(string? server, int level, ref NewUser user, out int wrongParameter);

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetUserSetInfo(string? server, string name, int level, ref UserPassword information, out int wrongParameter);

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetUserSetInfo(string? server, string name, int level, ref int flags, out int wrongParameter);

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetUserDel(string? server, string name);

  [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
  private static extern int NetLocalGroupAddMembers(string? server, string group, int level, ref string name, int count);

  [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
  private static extern bool DeleteProfileW(string id, string? path, string? computer);

  [DllImport("wtsapi32.dll", SetLastError = true, ExactSpelling = true)]
  private static extern bool WTSEnumerateProcessesW(nint server, int reserved, int version, out nint processes, out int count);

  [DllImport("wtsapi32.dll", ExactSpelling = true)]
  private static extern void WTSFreeMemory(nint memory);

  [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
  private static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint access, bool inherit, int process);

  [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
  private static extern bool TerminateProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle process, uint exitCode);

  [DllImport("advapi32.dll", ExactSpelling = true)]
  private static extern uint LsaOpenPolicy(nint system, ref ObjectAttributes attributes, uint access, out nint policy);

  [DllImport("advapi32.dll", ExactSpelling = true)]
  private static extern uint LsaRemoveAccountRights(nint policy, byte[] id, [MarshalAs(UnmanagedType.U1)] bool all, nint rights, uint count);

  [DllImport("advapi32.dll", ExactSpelling = true)]
  private static extern uint LsaClose(nint policy);

  [DllImport("advapi32.dll", ExactSpelling = true)]
  private static extern int LsaNtStatusToWinError(uint status);
}
