using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Majorsilence.Forms.Media.Tests
{
    // The entry point xunit would generate, except on macOS. AVFoundation does nothing until the process's main thread
    // turns its run loop, which an application's event loop does and a test host does not: without this every case that
    // opens a file times out there. So the tests run on a thread of their own and the main one only turns the loop.
    internal static partial class Program
    {
        public static int Main (string[] args)
        {
            if (!OperatingSystem.IsMacOS ())
                return Run (args);

            var result = 1;
            var tests = new Thread (() => result = Run (args)) { Name = "tests" };
            var core_foundation = NativeLibrary.Load ("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation");
            var default_mode = Marshal.ReadIntPtr (NativeLibrary.GetExport (core_foundation, "kCFRunLoopDefaultMode"));
            tests.Start ();

            while (tests.IsAlive) {
                // 1 is "finished": nothing to wait for, so the call returned at once, having still drained the main queue.
                if (CFRunLoopRunInMode (default_mode, 0.05, 0) == 1)
                    Thread.Sleep (2);
            }

            return result;
        }

        private static int Run (string[] args)
            => args.Any (arg => arg is "--server" or "--internal-msbuild-node")
                ? Xunit.MicrosoftTestingPlatform.TestPlatformTestFramework.RunAsync (args, SelfRegisteredExtensions.AddSelfRegisteredExtensions).GetAwaiter ().GetResult ()
                : Xunit.Runner.InProc.SystemConsole.ConsoleRunner.Run (args).GetAwaiter ().GetResult ();

        [LibraryImport ("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
        private static partial int CFRunLoopRunInMode (nint mode, double seconds, byte returnAfterSourceHandled);
    }
}
