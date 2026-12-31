using System.Drawing;
using System.Windows.Forms;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ChildApp;

/// <summary>The icon next to the clock of Windows. It turns orange from the first warning on, and when a parent is needed.</summary>
internal sealed class TrayIcon : IDisposable
{
  private const int LongestText = 127;

  private readonly Icon _normal = Load("icon.ico");
  private readonly Icon _attention = Load("icon-attention.ico");
  private readonly NotifyIcon _icon;

  public event Action? Clicked;

  public TrayIcon()
  {
    _icon = new() { Icon = _normal, ContextMenuStrip = new() };
    _icon.ContextMenuStrip.Items.Add(Texts.AppName, null, (_, _) => Clicked?.Invoke());
    _icon.MouseClick += (_, e) =>
    {
      if (e.Button == MouseButtons.Left)
      {
        Clicked?.Invoke();
      }
    };
  }

  public void Show(ChildState state, DateTimeOffset now)
  {
    var soon = TimeSpan.FromMinutes(state.Times.BeforeLock.DefaultIfEmpty(0).Max());
    _icon.Icon = !state.IsAllowed || state.FailingSince is not null || state.LocksAt - now <= soon ? _attention : _normal;
    var text = Texts.Short(state, now);
    _icon.Text = text.Length > LongestText ? text[..LongestText] : text;
    _icon.Visible = true;
  }

  public void Dispose()
  {
    _icon.Visible = false;
    _icon.ContextMenuStrip?.Dispose();
    _icon.Dispose();
    _normal.Dispose();
    _attention.Dispose();
  }

  /// <summary>In the size that Windows shows next to the clock, which depends on the screen.</summary>
  private static Icon Load(string name)
  {
    using var file = typeof(TrayIcon).Assembly.GetManifestResourceStream(name)!;
    return new(file, SystemInformation.SmallIconSize);
  }
}
