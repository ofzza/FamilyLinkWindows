using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Shows what the decider sends, warns before a lock, and reports whether somebody is at the PC. Ends with the connection, so that an update can replace it.</summary>
/// <param name="pipe">The name of the connection.</param>
/// <param name="isNew">Whether it runs in this account for the first time. Windows then asks about urgent notifications, while a parent may still be there.</param>
internal sealed class App(string pipe, bool isNew) : Application
{
  private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

  private readonly Warnings _warnings = new();
  private readonly TrayIcon _icon = new(Texts.AppName);
  private readonly Notifications _notifications = new(ChildAppNames.NotificationId, Texts.AppName, isUrgent: true);
  private StateWindow? _window;
  private ChildState? _state;

  /// <returns>The exit code, 0 when everything can be created.</returns>
  public static int Check()
  {
    var now = DateTimeOffset.Now;
    var state = new ChildState(true, now.AddMinutes(5), LockReason.Bedtime, now, now.AddHours(1));
    var app = new App("", isNew: false) { ThemeMode = Theme };
    app.ShowIcon(state, now);
    app._icon.Dispose();
    var window = new StateWindow();
    window.Show(state, now);
    var content = (UIElement)window.Content;
    content.Measure(new(1000, 1000));
    app._notifications.Create(Texts.First, "first", now.AddMinutes(1));
    _ = Signs.LastInput();
    _ = Sound.IsPlaying();
    return content.DesiredSize.Height > 0 ? 0 : 1;
  }

  /// <summary>The modern theme is known to fail together with high contrast.</summary>
  private static ThemeMode Theme => SystemParameters.HighContrast ? ThemeMode.None : ThemeMode.System;

  protected override void OnStartup(StartupEventArgs e)
  {
    base.OnStartup(e);
    ThemeMode = Theme;
    ShutdownMode = ShutdownMode.OnExplicitShutdown;
    _icon.Clicked += OpenWindow;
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
        PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, PipeOptions.Asynchronous, TokenImpersonationLevel.None, HandleInheritability.None);
      using var tooLong = new CancellationTokenSource(LongestWait);
      await client.ConnectAsync(tooLong.Token);
      _ = ReportAsync(client);
      using var reader = new StreamReader(client);
      while (await reader.ReadLineAsync() is { } line)
      {
        var isFirst = _state is null;
        _state = ChildState.Parse(line);
        if (isFirst && isNew)
        {
          _notifications.Show(Texts.First, "first");
        }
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

  /// <summary>Without reports, the time counts, so a problem here never stops the app.</summary>
  private async Task ReportAsync(NamedPipeClientStream client)
  {
    var signs = new Signs();
    var presence = new Presence(Signs.Now);
    var reportAt = Signs.Now;
    try
    {
      while (true)
      {
        presence.Look(Signs.Now, Signs.LastInput(), await signs.IsPlayingAsync());
        if (_state is { } state && Signs.Now >= reportAt)
        {
          reportAt = Signs.Now + Presence.ReportEvery;
          await client.WriteAsync(new[] { presence.Report(Signs.Now, state.PauseAfterMinutes) });
        }
        await Task.Delay(1000);
      }
    }
    catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
    {
      // The connection has ended, and so does the app.
    }
  }

  private void Refresh()
  {
    if (_state is not { } state)
    {
      return;
    }
    var now = DateTimeOffset.Now;
    if (_warnings.Next(state, now) is { } text)
    {
      _notifications.Show(text, "state", state.LocksAt);
    }
    ShowIcon(state, now);
    _window?.Show(state, now);
  }

  /// <summary>Orange from the first warning on, and when a parent is needed.</summary>
  private void ShowIcon(ChildState state, DateTimeOffset now)
  {
    var soon = TimeSpan.FromMinutes(state.Times.BeforeLock.DefaultIfEmpty(0).Max());
    _icon.Show(Texts.Short(state, now), !state.IsAllowed || state.FailingSince is not null || state.LocksAt - now <= soon);
  }

  private void OpenWindow()
  {
    if (_window is null)
    {
      _window = new();
      _window.Closed += (_, _) => _window = null;
      Refresh();
      _window.Show();
    }
    _window.Activate();
  }
}
