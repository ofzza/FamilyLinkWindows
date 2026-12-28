using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ChildApp;

/// <summary>A clock next to the one of Windows. It turns orange from the first warning on, and when a parent is needed.</summary>
internal sealed class TrayIcon : IDisposable
{
  private const int Size = 32;
  private const int LongestText = 127;

  private readonly Icon _normal = Draw(Color.FromArgb(0, 120, 212));
  private readonly Icon _attention = Draw(Color.FromArgb(202, 80, 16));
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
    var text = Texts.Headline(state, now);
    _icon.Text = text.Length > LongestText ? text[..LongestText] : text;
    _icon.Visible = true;
  }

  public void Dispose()
  {
    _icon.Visible = false;
    _icon.ContextMenuStrip?.Dispose();
    _icon.Dispose();
    foreach (var icon in new[] { _normal, _attention })
    {
      DestroyIcon(icon.Handle);
      icon.Dispose();
    }
  }

  private static Icon Draw(Color colour)
  {
    using var image = new Bitmap(Size, Size);
    using (var graphics = Graphics.FromImage(image))
    using (var face = new SolidBrush(colour))
    using (var hands = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
    {
      graphics.SmoothingMode = SmoothingMode.AntiAlias;
      graphics.FillEllipse(face, 1, 1, Size - 2, Size - 2);
      graphics.DrawLines(hands, [new Point(16, 8), new Point(16, 17), new Point(22, 20)]);
    }
    return Icon.FromHandle(image.GetHicon());
  }

  [DllImport("user32.dll")]
  private static extern bool DestroyIcon(IntPtr icon);
}
