using System.Windows;
using System.Windows.Controls;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Says how long the PC can be used, why it locks then, and whether a parent is needed.</summary>
internal sealed partial class StateWindow : Window
{
  public StateWindow()
  {
    InitializeComponent();
    Title = Texts.AppName;
  }

  public void Show(ChildState state, DateTimeOffset now)
  {
    Set(Headline, Texts.Headline(state, now));
    Set(Details, Texts.Details(state));
    Set(TimeLeft, Texts.Left(state, now));
    Set(Problem, Texts.Problem(state, now));
  }

  private static void Set(TextBlock block, string? text)
  {
    block.Text = text ?? "";
    block.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
  }
}
