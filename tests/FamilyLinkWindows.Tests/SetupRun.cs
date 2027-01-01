using System.Globalization;
using System.Text.RegularExpressions;
using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;
using static FamilyLinkWindows.Tests.Samples;

namespace FamilyLinkWindows.Tests;

/// <summary>Answers the questions of <c>--setup</c> in turn. The clock says 18:00. After the last answer, the input ends.</summary>
public abstract partial class SetupRun
{
  /// <summary>An answer that begins like this chooses the entry of the last menu with that text, as its number can change.</summary>
  private const char Entry = '#';

  private sealed partial class Answers(IEnumerable<string> answers, StringWriter output) : TextReader
  {
    private readonly Queue<string> _answers = new(answers);

    public override string? ReadLine() => !_answers.TryDequeue(out var answer) ? null : answer.StartsWith(Entry) ? Find(answer[1..]) : answer;

    private string Find(string text)
    {
      var menu = output.ToString().Split(Environment.NewLine).Reverse().SkipWhile(l => !Item().IsMatch(l)).TakeWhile(l => Item().IsMatch(l)).ToList();
      var found = menu.Where(l => l.Contains(text, StringComparison.Ordinal)).ToList();
      return found.Count == 1 ? Item().Match(found[0]).Groups[1].Value : throw new InvalidOperationException($"'{text}' is there {found.Count} times:\n{output}");
    }

    [GeneratedRegex("^  ([0-9]+)  ")]
    private static partial Regex Item();
  }

  private sealed class FakeAccounts : IWindowsAccounts
  {
    public IReadOnlyList<WindowsAccount> List() =>
    [
      new("S-1-5-21-1-1-1-1001", "kid", "Ana Example", IsAdministrator: false),
      new("S-1-5-21-1-1-1-1000", "parent", null, IsAdministrator: true),
    ];
  }

  /// <summary>The installed program. It decides as the real one, except for what a test says itself.</summary>
  private protected sealed class FakeInstalled(SetupRun test) : IInstalledProgram
  {
    public static readonly ChildState Free = new(true, null, null, null, null);
    public static readonly ChildState Locked = new(false, null, LockReason.Bedtime, null, null);

    /// <summary>What applies, or would if the rules were enabled, instead of what the real rules say.</summary>
    public Func<Assignment, ChildState>? State { get; set; }
    public bool HasRunBefore { get; set; } = true;
    public DateTimeOffset? GraceEnd { get; set; }

    /// <summary>What Family Link said last.</summary>
    public ScreenTimeRules? Last { get; set; }

    private static Decision Decide(Settings settings, Assignment assignment, ScreenTimeRules? last) =>
      new Decisions(settings, Zagreb, At(0), canLock: true).Decide(assignment, last is null ? null : new(last, At(18)), null, At(18), new(TimeSpan.Zero));

    public IReadOnlyList<string> Describe(Settings settings) => ["The decider is running."];
    public string Describe(Settings settings, Assignment assignment) => Decide(settings, assignment, Last).Text;
    public ScreenTimeRules? FindLastRules(Assignment assignment) => Last;
    public ChildState FindState(Settings settings, Assignment assignment) => State?.Invoke(assignment) ?? Decide(settings, assignment with { Enabled = true }, Last).State;
    public bool IsWelcomed(Assignment assignment) => HasRunBefore;
    public DateTimeOffset? FindGraceEnd(Settings settings) => GraceEnd;
    public ScreenTimeUsage FindUsage(Assignment assignment, DateOnly day) => new(TimeSpan.FromMinutes(45));

    public Settings ChangeForDecider(Func<Settings, Settings> change)
    {
      test.ChangesForDecider++;
      return test.Save(change);
    }
  }

  private protected static readonly TimeZoneInfo Tokyo = TimeZoneInfo.CreateCustomTimeZone("Asia/Tokyo", TimeSpan.FromHours(9), "(UTC+09:00) Osaka, Sapporo, Tokyo", null);
  private static readonly TimeZoneInfo[] Zones = [Zagreb, Tokyo, .. Enumerable.Range(1, 21).Select(i => TimeZoneInfo.CreateCustomTimeZone($"Zone {i}", TimeSpan.FromMinutes(i), $"Somewhere {i}", null))];

  private readonly StringWriter _output = new();

  private protected FakeReader Reader { get; } = new();

  /// <summary>How often a browser was made ready, and with which settings last.</summary>
  private protected int Opened { get; private set; }
  private protected Settings? OpenedWith { get; private set; }

  /// <summary>What was saved last, or <see langword="null"/> when nothing was.</summary>
  private protected Settings? Saved { get; private set; }

  /// <summary>What is in the file, which something else can change meanwhile.</summary>
  private protected Settings Current { get; set; } = new();

  private protected int ChangesForDecider { get; private set; }

  /// <summary>How often the reader had to start again.</summary>
  private protected int ChangesForReader { get; private set; }
  private protected int SignOuts { get; private set; }
  private protected Action OnSignOut { get; set; } = () => { };

  private protected string Output => _output.ToString();

  private protected static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

  /// <summary>As it is checked when it is really saved.</summary>
  private Settings Save(Func<Settings, Settings> change)
  {
    var changed = change(Current);
    var file = Path.GetTempFileName();
    try
    {
      changed.Save(file);
    }
    finally
    {
      File.Delete(file);
    }
    return Current = Saved = changed;
  }

  private protected async Task<bool> Run(Settings settings, FakeInstalled? installed, bool canOpenWindow, params string[] answers)
  {
    (Saved, Current, ChangesForDecider, ChangesForReader, SignOuts, Opened) = (null, settings, 0, 0, 0, 0);
    _output.GetStringBuilder().Clear();
    using var stop = new CancellationTokenSource();
    var setup = new Setup(
      s =>
      {
        Opened++;
        OpenedWith = s;
        return Reader;
      },
      new FakeAccounts(),
      change =>
      {
        ChangesForReader++;
        return Save(change);
      },
      () =>
      {
        SignOuts++;
        OnSignOut();
      },
      new(canOpenWindow, Zagreb, Zones, [BrowserKind.Edge, BrowserKind.Chrome], installed is null ? null : "s-1-5-21-1-1-1-1000"),
      new FakeTime(At(18), At(19), stop), new(new Answers(answers, _output), _output), installed);
    return await setup.RunAsync(settings, TestContext.Current.CancellationToken);
  }

  /// <summary>What runs by hand.</summary>
  private protected Task<bool> Run(Settings settings, params string[] answers) => Run(settings, null, canOpenWindow: true, answers);

  /// <summary>The installed program, used by the account "parent".</summary>
  private protected Task<bool> Run(FakeInstalled installed, Settings settings, params string[] answers) => Run(settings, installed, canOpenWindow: true, answers);

  /// <summary>The time zone is confirmed already, except in the tests about it.</summary>
  private protected static Settings Empty => new() { TimeZone = Zagreb.Id };

  /// <summary>An account without Family Link: bedtime from 21:30 to 07:00, and two hours on every day.</summary>
  private protected static Settings WithKid(Func<Assignment, Assignment>? change = null) => Empty with { ReadEveryMinutes = 7, Assignments = [(change ?? (a => a))(OnPc)] };

  private protected static Settings Enabled(ExtraTime? extra = null) => WithKid(a => a with { Enabled = true, ExtraTime = extra });

  /// <summary>An account that takes everything from Family Link except school time.</summary>
  private protected static Settings WithAnasPhone => Empty with { ReadEveryMinutes = 7, UseFamilyLink = true, Assignments = [AnasPhone] };

  private protected Assignment SavedKid => Assert.Single(Saved!.Assignments);
}
