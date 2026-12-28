using System.Runtime.InteropServices;
using FamilyLinkWindows.Messages;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace FamilyLinkWindows.ChildApp;

/// <summary>Shows notifications of Windows. Always urgent ones, as Windows hides all others during a full-screen game.</summary>
internal static class Notifications
{
  /// <param name="text">What it says.</param>
  /// <param name="tag">A newer one with the same tag replaces the one before.</param>
  /// <param name="until">When it is no longer of use, and disappears from the list of Windows.</param>
  public static void Show(string text, string tag, DateTimeOffset? until = null)
  {
    try
    {
      ToastNotificationManager.CreateToastNotifier(ChildAppNames.NotificationId).Show(Create(text, tag, until));
    }
    catch (COMException)
    {
      // Without its entry in the registry, for example. The icon and the window still work.
    }
  }

  public static ToastNotification Create(string text, string tag, DateTimeOffset? until)
  {
    var xml = new XmlDocument();
    xml.LoadXml("<toast scenario=\"urgent\"><visual><binding template=\"ToastGeneric\"><text/><text/></binding></visual></toast>");
    var texts = xml.GetElementsByTagName("text");
    texts[0].InnerText = Texts.AppName;
    texts[1].InnerText = text;
    return new(xml) { Tag = tag, ExpirationTime = until };
  }
}
