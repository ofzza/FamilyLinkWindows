namespace FamilyLinkWindows;

/// <summary>Asks the parent in the terminal.</summary>
/// <param name="input">What the parent types.</param>
/// <param name="output">What the parent sees.</param>
internal sealed class Terminal(TextReader input, TextWriter output)
{
  /// <summary>The parent has ended the input, for example with Ctrl+Z.</summary>
  public sealed class EndedException : Exception;

  public void WriteLine(string text = "") => output.WriteLine(text);

  /// <returns>The chosen item, or <see langword="null"/> when the parent chose 0.</returns>
  public T? Choose<T>(string question, IReadOnlyList<T> items, Func<T, string> describe, string none) where T : class
  {
    WriteLine();
    WriteLine(question);
    foreach (var (index, item) in items.Index())
    {
      WriteLine($"  {index + 1}  {describe(item)}");
    }
    WriteLine($"  0  {none}");
    while (true)
    {
      if (int.TryParse(Ask("Number: "), out var number) && number >= 0 && number <= items.Count)
      {
        return number == 0 ? null : items[number - 1];
      }
      WriteLine($"Enter a number from 0 to {items.Count}.");
    }
  }

  public bool Confirm(string question, bool yesByDefault)
  {
    while (true)
    {
      switch (Ask($"{question} {(yesByDefault ? "[Y/n]" : "[y/N]")} ").ToUpperInvariant())
      {
        case "": return yesByDefault;
        case "Y" or "YES": return true;
        case "N" or "NO": return false;
      }
    }
  }

  public string Ask(string question)
  {
    output.Write(question);
    output.Flush();
    return input.ReadLine()?.Trim() ?? throw new EndedException();
  }
}
