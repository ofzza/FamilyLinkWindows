using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>Starts the apps from the program's own folder, which a child cannot change. Needs full rights.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsSessionPrograms : ISessionPrograms
{
  private const uint CreateUnicodeEnvironment = 0x400;
  private const int NoSuchUser = 1317;

  private static readonly string ChildProgram = Path.Combine(AppContext.BaseDirectory, ChildAppNames.Folder, ChildAppNames.FileName);
  private static readonly string ParentProgram = Path.Combine(AppContext.BaseDirectory, ParentAppNames.Folder, ParentAppNames.FileName);

  private sealed class SessionApp(Process process, AppPipe pipe) : ISessionApp
  {
    public bool HasEnded => process.HasExited;

    public bool IsAway => pipe.Report.IsAway;

    public void Send(IAppState state) => pipe.Send(state);

    public void Dispose()
    {
      End(process);
      pipe.Dispose();
      process.Dispose();
    }
  }

  public ISessionApp Start(int session, string account, AppKind kind, bool isNew)
  {
    var pipe = new AppPipe(account, kind);
    try
    {
      return new SessionApp(Start(session, account, kind == AppKind.Parent ? ParentProgram : ChildProgram, $"--pipe {pipe.Name}{(isNew ? " --welcome" : "")}"), pipe);
    }
    catch
    {
      pipe.Dispose();
      throw;
    }
  }

  public bool Mute(int session, string account, TimeSpan longest)
  {
    using var process = Start(session, account, ChildProgram, "--mute");
    if (process.WaitForExit(longest))
    {
      return process.ExitCode == 0;
    }
    End(process);
    return false;
  }

  public void EndParentApps()
  {
    foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ParentProgram)))
    {
      using (process)
      {
        if (IsFrom(process, ParentProgram))
        {
          End(process);
        }
      }
    }
  }

  /// <summary>Another program can have the same name.</summary>
  private static bool IsFrom(Process process, string program)
  {
    try
    {
      return string.Equals(process.MainModule?.FileName, program, StringComparison.OrdinalIgnoreCase);
    }
    catch (Exception e) when (e is InvalidOperationException or Win32Exception)
    {
      // It has ended, or belongs to Windows.
      return false;
    }
  }

  private static void End(Process process)
  {
    try
    {
      process.Kill();
      // Its files can only be replaced afterwards.
      process.WaitForExit(TimeSpan.FromSeconds(2));
    }
    catch (Exception e) when (e is InvalidOperationException or Win32Exception)
    {
      // It has ended by itself.
    }
  }

  private static Process Start(int session, string account, string program, string arguments)
  {
    if (!WTSQueryUserToken(session, out var token))
    {
      throw new Win32Exception();
    }
    var environment = IntPtr.Zero;
    try
    {
      using (var identity = new WindowsIdentity(token))
      {
        // Somebody else can have signed in since the session was looked at.
        if (!string.Equals(identity.User?.Value, account, StringComparison.OrdinalIgnoreCase))
        {
          throw new Win32Exception(NoSuchUser);
        }
      }
      if (!CreateEnvironmentBlock(out environment, token, false))
      {
        throw new Win32Exception();
      }
      var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = @"winsta0\default" };
      var command = $"\"{program}\" {arguments}\0".ToCharArray();
      if (!CreateProcessAsUserW(token, program, command, 0, 0, false, CreateUnicodeEnvironment, environment, Path.GetDirectoryName(program), ref startup, out var started))
      {
        throw new Win32Exception();
      }
      try
      {
        // As long as its own handle is open, the number cannot belong to another process.
        var process = Process.GetProcessById(started.ProcessId);
        _ = process.SafeHandle;
        return process;
      }
      catch (ArgumentException e)
      {
        throw new Win32Exception($"It has ended at once: {e.Message}");
      }
      finally
      {
        CloseHandle(started.Thread);
        CloseHandle(started.Process);
      }
    }
    finally
    {
      if (environment != IntPtr.Zero)
      {
        DestroyEnvironmentBlock(environment);
      }
      CloseHandle(token);
    }
  }

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  private struct StartupInfo
  {
    public int Size;
    public string? Reserved;
    public string? Desktop;
    public string? Title;
    public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
    public short ShowWindow, Reserved2Size;
    public IntPtr Reserved2, StdInput, StdOutput, StdError;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct ProcessInformation
  {
    public IntPtr Process, Thread;
    public int ProcessId, ThreadId;
  }

  [DllImport("wtsapi32.dll", SetLastError = true)]
  private static extern bool WTSQueryUserToken(int session, out IntPtr token);

  [DllImport("userenv.dll", SetLastError = true)]
  private static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, bool inherit);

  [DllImport("userenv.dll")]
  private static extern bool DestroyEnvironmentBlock(IntPtr environment);

  [DllImport("kernel32.dll")]
  private static extern bool CloseHandle(IntPtr handle);

  [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
  private static extern bool CreateProcessAsUserW(IntPtr token, string application, [In, Out] char[] command, IntPtr processAttributes, IntPtr threadAttributes,
    bool inheritHandles, uint flags, IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInformation process);
}
