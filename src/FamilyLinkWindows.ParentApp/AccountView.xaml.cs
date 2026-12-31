using System.Windows.Controls;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows.ParentApp;

/// <summary>What applies to one Windows account. Both windows show it in the same way.</summary>
internal sealed partial class AccountView : UserControl
{
  public AccountView()
  {
    InitializeComponent();
    More.Header = Texts.More;
  }

  public void Show(ParentAccount account, DateTimeOffset now)
  {
    AccountName.Text = account.Name;
    Follows.Text = ParentTexts.Follows(account);
    Headline.Text = ParentTexts.Headline(account, now);
    Look.Set(Below, ParentTexts.Below(account, now));
    var lines = ParentTexts.Breakdown(account, now);
    Breakdown.Text = string.Join('\n', lines);
    More.Visibility = Look.If(lines.Count > 0);
  }
}
