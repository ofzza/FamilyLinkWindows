# FamilyLink.Reader.Tests

Tests of [`FamilyLink.Reader`](../../src/FamilyLink.Reader/README.md). All answers, ids and names are invented, and nothing reaches Google.

| File                                  |                                                                                        |
| ------------------------------------- | -------------------------------------------------------------------------------------- |
| `Answers.cs`                          | Invented answers in the format of Google                                               |
| `TimeLimitsTests.cs`                  | Every kind of rule, change and action, and what is new or missing                      |
| `ChangedAnswerTests.cs`               | Replaces every single part of an answer, which has to be noticed or make no difference |
| `FamilyTests.cs`                      | Children and devices                                                                   |
| `FamilyLinkReaderTests.cs`            | The reader without a browser                                                           |
| `BrowserTest.cs`, `InBrowserTests.cs` | The real script in a hidden Edge, with the test in place of Google. Windows only       |
| `BrowserFactAttribute.cs`             | Skips those tests on other systems                                                     |
