using System.Text.Json.Nodes;

namespace FamilyLink.Reader.Tests;

public sealed class FamilyTests
{
  private static AnswerPart Members(string json) => Answers.Part(JsonNode.Parse(json), "members");
  private static AnswerPart Usage(string json) => Answers.Part(JsonNode.Parse(json), "appsandusage");

  [Fact]
  public void OnlySupervisedMembers_AreChildren()
  {
    var children = Family.Children(Members("""
      { "members": [
        { "userId": "1", "profile": { "displayName": "Parent" } },
        { "userId": "2", "profile": { "displayName": "Ana", "email": "ana@example.com" }, "memberSupervisionInfo": { "isSupervisedMember": true } },
        { "userId": "3", "profile": {}, "memberSupervisionInfo": { "isSupervisedMember": true } },
        { "userId": "4", "profile": { "displayName": "Grown up" }, "memberSupervisionInfo": { "isSupervisedMember": false } }
      ] }
      """));

    Assert.Equal([("2", "Ana", "ana@example.com"), ("3", "Child", null)], children.Select(c => (c.Id, c.Name, c.Email)));
  }

  [Fact]
  public void ADevice_HasTheNameThatPeopleGaveIt_OrElseItsModel()
  {
    var devices = Family.Devices(Usage("""
      { "deviceInfo": [
        { "deviceId": "a", "displayInfo": { "friendlyName": "Ana's phone", "model": "Phone 1" } },
        { "deviceId": "b", "displayInfo": { "model": "Tablet 2" } },
        { "deviceId": "c" }
      ] }
      """));

    Assert.Equal([new("a", "Ana's phone"), new("b", "Tablet 2"), new("c", "Device")], devices);
  }

  [Fact]
  public void AChildWithoutDevices_HasNone() => Assert.Empty(Family.Devices(Usage("{}")));

  [Theory]
  [InlineData("{}")]
  [InlineData("[]")]
  [InlineData("""{ "members": "none" }""")]
  [InlineData("""{ "members": [{ "memberSupervisionInfo": { "isSupervisedMember": true } }] }""")]
  [InlineData("""{ "members": [{ "userId": "2", "memberSupervisionInfo": { "isSupervisedMember": "yes" } }] }""")]
  public void AChangedAnswer_IsNotUnderstood(string json) =>
    Assert.Equal(ReadProblem.NotUnderstood, Assert.Throws<FamilyLinkException>(() => Family.Children(Members(json))).Problem);
}
