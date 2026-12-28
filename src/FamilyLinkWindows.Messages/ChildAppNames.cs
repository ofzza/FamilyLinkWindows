namespace FamilyLinkWindows.Messages;

/// <summary>What the program and the child's app have to agree on.</summary>
public static class ChildAppNames
{
  /// <summary>Under this name, Windows knows the notifications. It must not change, as the answer of the child is kept for it.</summary>
  public const string NotificationId = "FamilyLinkWindows.ChildApp";

  /// <summary>Its folder in the one of the program.</summary>
  public const string Folder = "child-app";

  public const string FileName = "FamilyLinkWindows.ChildApp.exe";
}
