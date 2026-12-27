using FamilyLinkWindows;

if (!OperatingSystem.IsWindows())
{
  Console.Error.WriteLine("This program only works on Windows.");
  return 1;
}

return args is [var only] && new[] { "--setup", "/setup" }.Contains(only, StringComparer.OrdinalIgnoreCase)
  ? await SetupCommand.RunAsync()
  : await ProgramSetup.RunAsync(args);
