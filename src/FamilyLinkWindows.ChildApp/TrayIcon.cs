using System.Drawing;
using System.Windows.Forms;

namespace FamilyLinkWindows.ChildApp;

/// <summary>The icon next to the clock of Windows, blue or orange. The parent's app uses it too.</summary>
/// <remarks>Windows shows <see cref="LongestText"/> characters at most.</remarks>
internal sealed class TrayIcon : IDisposable
{
  private const int LongestText = 127;

  private readonly Icon _normal = Load("icon.ico");
  private readonly Icon _attention = Load("icon-attention.ico");
  private readonly NotifyIcon _icon;

  public event Action? Clicked;

  /// <param name="name">What the menu calls the app.</param>
  public TrayIcon(string name)
  {
    _icon = new() { Icon = _normal, ContextMenuStrip = new() };
    _icon.ContextMenuStrip.Items.Add(name, null, (_, _) => Clicked?.Invoke());
    _icon.MouseClick += (_, e) =>
    {
      if (e.Button == MouseButtons.Left)
      {
        Clicked?.Invoke();
      }
    };
  }

  /// <param name="text">What it says when the mouse is over it.</param>
  /// <param name="needsAttention">Whether it is orange.</param>
  public void Show(string text, bool needsAttention)
  {
    _icon.Icon = needsAttention ? _attention : _normal;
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
