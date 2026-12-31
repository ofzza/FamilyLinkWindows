namespace FamilyLinkWindows.Messages;

/// <summary>What the program and the parent's app have to agree on.</summary>
public static class ParentAppNames
{
  /// <summary>Under this name, Windows knows the notifications. It must not change, as the answer of the parent is kept for it.</summary>
  public const string NotificationId = "FamilyLinkWindows.ParentApp";

  /// <summary>Its folder in the one of the program.</summary>
  public const string Folder = "parent-app";

  public const string FileName = "FamilyLinkWindows.ParentApp.exe";
}
