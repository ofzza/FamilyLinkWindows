using System.Text.Json.Serialization;
using FamilyLink.Core;

namespace FamilyLinkWindows;

/// <summary>Something with an id that stays the same, and the name it had when it was chosen.</summary>
internal sealed record Named(string Id, string Name);

/// <summary>Where a rule comes from.</summary>
internal enum Source { Off, Pc, FamilyLink }

/// <summary>The rules that each have a source of their own.</summary>
internal enum RuleKind { Bedtime, SchoolTime, DailyLimit }

/// <summary>One rule of an account.</summary>
internal sealed record RuleSetting<T> where T : struct
{
  public Source Source { get; init; } = Source.Pc;

  /// <summary>What a parent has set on the PC. It stays while the rule is off, or comes from Family Link.</summary>
  public Week<T> OnPc { get; init; } = Week<T>.Empty;
}

/// <summary>A device in Family Link whose rules can apply.</summary>
internal sealed record Followed(Named Child, Named Device);

/// <summary>A Windows account of a child, with where each of its rules comes from.</summary>
/// <param name="Account">The Windows account, by its security identifier, which survives a new name.</param>
internal sealed record Assignment(Named Account)
{
  /// <summary>The device to follow, or <see langword="null"/> when nothing comes from Family Link.</summary>
  public Followed? Follows { get; init; }

  /// <summary>Whether the rules apply. Otherwise, the program only reports what it would do, and counts no time.</summary>
  public bool Enabled { get; init; }

  public RuleSetting<Hours> Bedtime { get; init; } = new();

  public RuleSetting<Hours> SchoolTime { get; init; } = new();

  public RuleSetting<TimeSpan> DailyLimit { get; init; } = new();

  /// <summary>Whether a parent's locks, unlocks and bonus time in Family Link count here.</summary>
  public bool FamilyLinkActions { get; init; }

  /// <summary>The last lock or unlock on the PC.</summary>
  public ParentAction? ParentAction { get; init; }

  /// <summary>What a parent has given last. It can be over.</summary>
  public ExtraTime? ExtraTime { get; init; }

  /// <summary>Only then does it matter whether Family Link can be read.</summary>
  [JsonIgnore]
  public bool TakesFromFamilyLink => FamilyLinkActions || Enum.GetValues<RuleKind>().Any(r => SourceOf(r) == Source.FamilyLink);

  /// <summary>Whether anything can restrict the account later, apart from a lock.</summary>
  [JsonIgnore]
  public bool HasRules => TakesFromFamilyLink || Enum.GetValues<RuleKind>().Any(r => SourceOf(r) == Source.Pc && OnPc(r) != WeekText.None);

  public Source SourceOf(RuleKind rule) => rule switch
  {
    RuleKind.Bedtime => Bedtime.Source,
    RuleKind.SchoolTime => SchoolTime.Source,
    _ => DailyLimit.Source,
  };

  public Assignment WithSource(RuleKind rule, Source source) => rule switch
  {
    RuleKind.Bedtime => this with { Bedtime = Bedtime with { Source = source } },
    RuleKind.SchoolTime => this with { SchoolTime = SchoolTime with { Source = source } },
    _ => this with { DailyLimit = DailyLimit with { Source = source } },
  };

  /// <summary>What is set on the PC, in the words of <see cref="WeekText"/>.</summary>
  public string OnPc(RuleKind rule) => rule switch
  {
    RuleKind.Bedtime => WeekText.Write(Bedtime.OnPc),
    RuleKind.SchoolTime => WeekText.Write(SchoolTime.OnPc),
    _ => WeekText.Write(DailyLimit.OnPc),
  };

  /// <exception cref="SettingsException">The words are not understood.</exception>
  public Assignment WithOnPc(RuleKind rule, string week) => rule switch
  {
    RuleKind.Bedtime => this with { Bedtime = Bedtime with { OnPc = WeekText.ReadHours(week) } },
    RuleKind.SchoolTime => this with { SchoolTime = SchoolTime with { OnPc = WeekText.ReadHours(week) } },
    _ => this with { DailyLimit = DailyLimit with { OnPc = WeekText.ReadAmounts(week) } },
  };
}
