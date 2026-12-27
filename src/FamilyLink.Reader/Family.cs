namespace FamilyLink.Reader;

/// <summary>Understands who is in the family, and which devices the children have.</summary>
internal static class Family
{
  /// <summary>The supervised children in the answer to <c>families/mine/members</c>, without their devices.</summary>
  public static IReadOnlyList<Child> Children(AnswerPart answer)
  {
    var members = answer["members"];
    // The parent is a member too, so there is always at least one.
    return members.IsMissing
      ? throw members.Unexpected()
      : [.. members.Items().Where(IsSupervised).Select(ReadChild)];
  }

  /// <summary>The devices in the answer to <c>appsandusage</c>.</summary>
  public static IReadOnlyList<Device> Devices(AnswerPart answer) =>
    [.. answer["deviceInfo"].Items().Select(d =>
    {
      var names = d["displayInfo"];
      return new Device(d["deviceId"].Text(), NameOf(names["friendlyName"], NameOf(names["model"], "Device")));
    })];

  private static Child ReadChild(AnswerPart member)
  {
    var profile = member["profile"];
    return new(member["userId"].Text(), NameOf(profile["displayName"], "Child"), []) { Email = profile["email"].IsText ? profile["email"].Text() : null };
  }

  private static bool IsSupervised(AnswerPart member)
  {
    var supervised = member["memberSupervisionInfo"]["isSupervisedMember"];
    return !supervised.IsMissing && supervised.Truth();
  }

  /// <summary>A name is only shown, so the rules can be followed without one.</summary>
  private static string NameOf(AnswerPart name, string fallback) => name.IsText ? name.Text() : fallback;
}
