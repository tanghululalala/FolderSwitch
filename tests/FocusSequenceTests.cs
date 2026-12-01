using System;

namespace FolderSwitch
{
    internal static class FocusSequenceTests
    {
        private static readonly WindowReference Dialog = Window(11, 10, WindowKind.Dialog, 77);
        private static readonly WindowReference OtherDialog = Window(22, 10, WindowKind.Dialog);
        private static readonly WindowReference Explorer = Window(33, 30, WindowKind.Explorer);
        private static readonly WindowReference Xyplorer = Window(44, 40, WindowKind.Xyplorer);
        private static readonly WindowReference Other = Window(55, 50, WindowKind.Other);
        private static readonly WindowReference Switcher = Window(66, 30, WindowKind.ShellSwitcher);
        private static readonly WindowReference Owner = Window(77, 10, WindowKind.Other);
        private static readonly WindowReference StartingDialog = Window(11, 10, WindowKind.DialogCandidate, 77);

        public static void Main()
        {
            Expect("same dialog returns to Explorer directory", Explorer, Dialog, Explorer, Dialog);
            Expect("same dialog returns to XYplorer directory", Xyplorer, Dialog, Xyplorer, Dialog);
            Expect("opening a new dialog leaves its path alone", null, Explorer, Dialog);
            Expect("a different dialog leaves its path alone", null, Dialog, Explorer, OtherDialog);
            Expect("reused handle from another process is a different dialog", null,
                Dialog, Explorer, Window(11, 99, WindowKind.Dialog));
            Expect("unrelated application cancels the sequence", null, Dialog, Explorer, Other, Dialog);
            Expect("the most recently focused manager supplies the directory", Xyplorer,
                Dialog, Explorer, Xyplorer, Dialog);
            Expect("a duplicate dialog event does not repeat the navigation", null,
                Dialog, Explorer, Dialog, Dialog);
            Expect("duplicate manager events preserve the sequence", Explorer,
                Dialog, Explorer, Explorer, Dialog);
            Expect("system task switching UI does not interrupt a round trip", Xyplorer,
                Dialog, Switcher, Xyplorer, Switcher, Dialog);
            Expect("an initializing dialog is matched after its controls appear", Explorer,
                StartingDialog, Explorer, Dialog);
            Expect("modal owner activation on the return trip does not reset the sequence", Xyplorer,
                Dialog, Xyplorer, Owner, Dialog);
            Expect("another window in the same app still cancels the sequence", null,
                Dialog, Xyplorer, Window(78, 10, WindowKind.Other), Dialog);
            Expect("a transiently unready return can be validated before navigation", Explorer,
                Dialog, Explorer, StartingDialog);
            Expect("unrelated initializing dialog is not the original target", null,
                Dialog, Explorer, Window(24, 10, WindowKind.DialogCandidate));
            ExpectRepeatedReturns();
            ExpectRepeatedReturnsThroughWindowsStaging();
            Console.WriteLine("17 focus sequence checks passed.");
            FolderPathTests.Run();
            StartupRegistrationTests.Run();
            AppUpdatesTests.Run();
        }

        private static WindowReference Window(int handle, uint process, WindowKind kind, int owner = 0)
        {
            return new WindowReference(new IntPtr(handle), process, kind, new IntPtr(owner));
        }

        private static void Expect(string name, WindowReference expected, params WindowReference[] windows)
        {
            FocusSequence sequence = new FocusSequence();
            WindowReference actual = null;
            foreach (WindowReference window in windows)
                actual = sequence.Observe(window);

            if (!Object.ReferenceEquals(expected, actual))
                throw new InvalidOperationException(name);
        }

        private static void ExpectRepeatedReturns()
        {
            FocusSequence sequence = new FocusSequence();
            if (sequence.Observe(Dialog) != null)
                throw new InvalidOperationException("Initial dialog should not navigate.");

            foreach (WindowReference manager in new[] { Explorer, Explorer, Xyplorer })
            {
                if (sequence.Observe(manager) != null || sequence.Observe(Dialog) != manager
                    || sequence.Observe(Dialog) != null)
                    throw new InvalidOperationException("Each return should navigate once, even for the same manager.");
            }
        }

        private static void ExpectRepeatedReturnsThroughWindowsStaging()
        {
            FocusSequence sequence = new FocusSequence();
            sequence.Observe(Dialog);
            sequence.Observe(Explorer);
            if (sequence.Observe(Dialog) != Explorer)
                throw new InvalidOperationException("Initial round trip failed.");

            foreach (string className in new[] { "ForegroundStaging", "XamlExplorerHostIslandWindow" })
            {
                WindowKind kind = TrayContext.IsShellSwitcher(className) ? WindowKind.ShellSwitcher : WindowKind.Other;
                WindowReference transition = Window(800, 30, kind);
                sequence.Observe(transition);
                sequence.Observe(Explorer);
                sequence.Observe(transition);
                if (sequence.Observe(Dialog) != Explorer)
                {
                    Console.Error.WriteLine("Lost a repeated round trip during " + className);
                    Environment.Exit(1);
                }
            }
        }
    }
}
