using System.Windows.Controls;
using FamilyLink.Reader;

namespace FamilyLinkWindows.ParentApp;

/// <summary>Chooses a child, and one of its devices.</summary>
internal sealed partial class FollowForm : UserControl
{
  /// <summary>The address tells apart children with similar names.</summary>
  private sealed record Choice(Child Child)
  {
    public string Text => Child.Email is null ? Child.Name : $"{Child.Name} ({Child.Email})";
  }

  public FollowForm()
  {
    InitializeComponent();
    Child.SelectionChanged += (_, _) =>
    {
      Device.ItemsSource = (Child.SelectedItem as Choice)?.Child.Devices;
      Device.SelectedIndex = Device.Items.Count == 1 ? 0 : -1;
    };
  }

  public Followed? Chosen => Child.SelectedItem is Choice { Child: var child } && Device.SelectedItem is Device device ? new(new(child.Id, child.Name), new(device.Id, device.Name)) : null;

  /// <param name="children">The children to choose from.</param>
  /// <param name="current">What is chosen now, if anything.</param>
  public void Load(IReadOnlyList<Child> children, Assignment? current)
  {
    var choices = children.Select(c => new Choice(c)).ToList();
    Child.ItemsSource = choices;
    Child.SelectedItem = choices.Find(c => c.Child.Id == current?.Follows?.Child.Id) ?? (choices.Count == 1 ? choices[0] : null);
    if (current?.Follows is { } follows)
    {
      Device.SelectedItem = (Child.SelectedItem as Choice)?.Child.Devices.FirstOrDefault(d => d.Id == follows.Device.Id);
    }
  }
}
