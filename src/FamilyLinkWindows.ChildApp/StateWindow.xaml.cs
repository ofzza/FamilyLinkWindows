using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Says how much time is left, when the PC locks, and whether a parent is needed. Everything else only shows up when asked for.</summary>
internal sealed partial class StateWindow : Window
{
  public StateWindow()
  {
    InitializeComponent();
    Title = Texts.AppName;
    More.Header = Texts.More;
    using var icon = GetType().Assembly.GetManifestResourceStream("icon.ico")!;
    Icon = BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
  }

  public void Show(ChildState state, DateTimeOffset now)
  {
    Set(Headline, Texts.Headline(state, now));
    Set(Below, Texts.Below(state, now));
    Set(Problem, Texts.Problem(state));
    var lines = Texts.Breakdown(state, now);
    Breakdown.Text = string.Join('\n', lines);
    More.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
  }

  private static void Set(TextBlock block, string? text)
  {
    block.Text = text ?? "";
    block.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
  }
}
