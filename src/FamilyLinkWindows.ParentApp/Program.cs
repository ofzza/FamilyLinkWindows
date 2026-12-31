using System.Windows;
using FamilyLinkWindows.ParentApp;

// The decider starts this in the session of a parent, with the rights of the parent:
//   --pipe <name>                 shows what the decider sends, until the connection ends
// A button there starts it again, after Windows has asked for approval:
//   --manage <page> [<account>]   the window for changes
// And for tests:
//   --check [<folder>]            creates everything without showing it, or draws it into pictures
return args switch
{
  ["--pipe", var name] => Run(() => new App(name).Run()),
  ["--manage", var page] => Run(() => ManageApp.Run(page, null)),
  ["--manage", var page, var account] => Run(() => ManageApp.Run(page, account)),
  ["--check"] => Run(() => Check.Run(null)),
  ["--check", var folder] => Run(() => Check.Run(folder)),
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
