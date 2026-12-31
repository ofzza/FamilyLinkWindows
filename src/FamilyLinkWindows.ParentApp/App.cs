using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using FamilyLinkWindows.ChildApp;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>
/// The icon next to the clock, with a window that only shows the state. It has no special rights and can only read what the
/// decider sends. Ends with the connection, so that an update can replace it.
/// </summary>
/// <param name="pipe">The name of the connection.</param>
internal sealed class App(string pipe) : Application
{
  private const int Declined = 1223;
  private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

  private readonly ParentNotices _notices = new();
  private readonly TrayIcon _icon = new(ParentTexts.AppName);
  private readonly Notifications _notifications = new(ParentAppNames.NotificationId, ParentTexts.AppName, isUrgent: false);
  private StateWindow? _window;
  private ParentState? _state;

  /// <summary>The window for changes, once Windows has approved it.</summary>
  private Process? _manage;

  protected override void OnStartup(StartupEventArgs e)
  {
    base.OnStartup(e);
    Look.Prepare(this, Look.Theme);
    ShutdownMode = ShutdownMode.OnExplicitShutdown;
    _icon.Clicked += Open;
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    timer.Tick += (_, _) => Refresh();
    timer.Start();
    _ = ReadAsync();
  }

  protected override void OnExit(ExitEventArgs e)
  {
    // Windows would otherwise show it until somebody moves the mouse over it.
    _icon.Dispose();
    base.OnExit(e);
  }

  private async Task ReadAsync()
  {
    try
    {
      await using var client = new NamedPipeClientStream(".", pipe,
        // Not more than the decider allows, as nothing works otherwise.
        PipeAccessRights.Read | PipeAccessRights.Synchronize, PipeOptions.Asynchronous, TokenImpersonationLevel.None, HandleInheritability.None);
      using var tooLong = new CancellationTokenSource(LongestWait);
      await client.ConnectAsync(tooLong.Token);
      using var reader = new StreamReader(client);
      while (await reader.ReadLineAsync() is { } line)
      {
        _state = ParentState.Parse(line);
        Refresh();
      }
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException)
    {
      // The decider notices that this has ended, and starts it again.
    }
    finally
    {
      // After any other problem too, as it would go on showing an old state.
      Shutdown();
    }
  }

  private void Refresh()
  {
    if (_state is not { } state)
    {
      return;
    }
    var now = DateTimeOffset.Now;
    if (_notices.Next(state, now) is { } text)
    {
      _notifications.Show(text, "state");
    }
    _icon.Show(ParentTexts.Short(state, now), state.Problem is { NeedsParent: true });
    _window?.Show(state, now);
  }

  private void Open()
  {
    if (_manage is { HasExited: false } manage)
    {
      // Its state is as good as the one here, and it can do more.
      SwitchToThisWindow(manage.MainWindowHandle, true);
      return;
    }
    if (_window is null)
    {
      _window = new();
      _window.Closed += (_, _) => _window = null;
      _window.ChangeRequested += Manage;
      Refresh();
      _window.Show();
    }
    _window.Activate();
  }

  /// <summary>Lets Windows ask for approval, and then replaces the window here with the one for changes.</summary>
  private void Manage(string page, string? account)
  {
    try
    {
      _manage?.Dispose();
      _manage = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, account is null ? ["--manage", page] : ["--manage", page, account])
      {
        UseShellExecute = true, // the only way to get Windows' prompt
        Verb = "runas",
      });
      _window?.Close();
    }
    catch (Win32Exception e)
    {
      _manage = null;
      if (e.NativeErrorCode != Declined)
      {
        MessageBox.Show($"Windows could not ask for approval: {e.Message}", ParentTexts.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
      }
    }
  }

  [DllImport("user32.dll")]
  private static extern void SwitchToThisWindow(IntPtr window, bool isAltTab);
}
