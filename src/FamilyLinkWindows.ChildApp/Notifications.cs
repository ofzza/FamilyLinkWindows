using System.Runtime.InteropServices;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Shows notifications of Windows. The parent's app uses it too.</summary>
/// <param name="id">Under which name Windows knows the app.</param>
/// <param name="title">The first line of each.</param>
/// <param name="isUrgent">Whether they also show up during a full-screen game. Windows asks once whether the app may do that.</param>
internal sealed class Notifications(string id, string title, bool isUrgent)
{
  /// <param name="text">What it says.</param>
  /// <param name="tag">A newer one with the same tag replaces the one before.</param>
  /// <param name="until">When it is no longer of use, and disappears from the list of Windows.</param>
  public void Show(string text, string tag, DateTimeOffset? until = null)
  {
    try
    {
      ToastNotificationManager.CreateToastNotifier(id).Show(Create(text, tag, until));
    }
    catch (COMException)
    {
      // Without its entry in the registry, for example. The icon and the window still work.
    }
  }

  public ToastNotification Create(string text, string tag, DateTimeOffset? until)
  {
    var xml = new XmlDocument();
    xml.LoadXml($"<toast{(isUrgent ? " scenario=\"urgent\"" : "")}><visual><binding template=\"ToastGeneric\"><text/><text/></binding></visual></toast>");
    var texts = xml.GetElementsByTagName("text");
    texts[0].InnerText = title;
    texts[1].InnerText = text;
    return new(xml) { Tag = tag, ExpirationTime = until };
  }
}
