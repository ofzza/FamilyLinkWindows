namespace FamilyLinkWindows.Messages;

/// <summary>What the decider tells an app that it runs in the session of somebody. Has to be equal when it says the same, as only changes are sent.</summary>
public interface IAppState
{
  /// <summary>One line of text, for the connection between both programs.</summary>
  string ToLine();
}
