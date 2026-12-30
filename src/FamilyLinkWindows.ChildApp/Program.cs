using FamilyLinkWindows.ChildApp;

// The decider starts this in the session of the child, with the rights of the child:
//   --pipe <name>   shows what the decider sends, until the connection ends. With --welcome, it shows a first notification
//   --mute          mutes the sound of the PC, and ends
//   --check         creates everything without showing it, for a test
return args switch
{
  ["--mute"] => Sound.MuteAll(),
  ["--pipe", var name] => Run(() => new App(name, isNew: false).Run()),
  ["--pipe", var name, "--welcome"] => Run(() => new App(name, isNew: true).Run()),
  ["--check"] => Run(App.Check),
  _ => 2,
};

// WPF needs such a thread, which the main one is not.
static int Run(Func<int> work)
{
  var code = 1;
  var thread = new Thread(() => code = work());
  thread.SetApartmentState(ApartmentState.STA);
  thread.Start();
  thread.Join();
  return code;
}
