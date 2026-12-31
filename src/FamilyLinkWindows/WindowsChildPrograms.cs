using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>Starts the child's app from the program's own folder, which a child cannot change. Needs full rights.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsChildPrograms : IChildPrograms
{
  private const uint CreateUnicodeEnvironment = 0x400;
  private const int NoSuchUser = 1317;

  private static readonly string Program = Path.Combine(AppContext.BaseDirectory, ChildAppNames.Folder, ChildAppNames.FileName);

  private sealed class ChildApp(Process process, ChildPipe pipe) : IChildApp
  {
    public bool HasEnded => process.HasExited;

    public bool IsAway => pipe.Report.IsAway;

    public void Send(ChildState state) => pipe.Send(state);

    public void Dispose()
    {
      End(process);
      pipe.Dispose();
      process.Dispose();
    }
  }

  public IChildApp Start(int session, string account, bool isNew)
  {
    var pipe = new ChildPipe(account);
    try
    {
      return new ChildApp(Start(session, account, $"--pipe {pipe.Name}{(isNew ? " --welcome" : "")}"), pipe);
    }
    catch
    {
      pipe.Dispose();
      throw;
    }
  }

  public bool Mute(int session, string account, TimeSpan longest)
  {
    using var process = Start(session, account, "--mute");
    if (process.WaitForExit(longest))
    {
      return process.ExitCode == 0;
    }
    End(process);
    return false;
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

  private static Process Start(int session, string account, string arguments)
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
      var command = $"\"{Program}\" {arguments}\0".ToCharArray();
      if (!CreateProcessAsUserW(token, Program, command, 0, 0, false, CreateUnicodeEnvironment, environment, Path.GetDirectoryName(Program), ref startup, out var started))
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
        throw new Win32Exception($"The child's app has ended at once: {e.Message}");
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
