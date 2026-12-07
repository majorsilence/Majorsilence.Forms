using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Majorsilence.Forms.Tests
{
    public class AvaloniaHostWheelTests
    {
        // Avalonia reports a wheel in lines, WinForms code expects multiples of 120. A host that casts the value
        // straight to an int delivers 1 or 2 per notch, which scrolls nothing. The single-view host is only
        // compiled for browser, Android and iOS, which this suite does not run, so the sources are what is checked.
        // The window host and the presenter are also driven with real wheel input, and what reaches a control is
        // checked, in Majorsilence.Forms.Theming.Avalonia.Tests/AvaloniaHostWheelTests.cs.
        [Fact]
        public void EveryHostThatTakesTheWheel_ConvertsItsDeltas ()
        {
            var folder = Path.Combine (RepoRoot (), "src", "Majorsilence.Forms.Avalonia");
            var hosts = Directory.EnumerateFiles (folder, "*.cs")
                .Select (path => (Name: Path.GetFileName (path), Source: File.ReadAllText (path)))
                .Where (file => file.Source.Contains ("override void OnPointerWheelChanged", StringComparison.Ordinal))
                .ToList ();

            Assert.Equal (3, hosts.Count); // window, presenter, single view
            Assert.All (hosts, host => {
                Assert.True (host.Source.Contains ("_wheel.Add (e.Delta.X, e.Delta.Y)", StringComparison.Ordinal),
                    $"{host.Name} does not convert the wheel delta with WheelDeltaAccumulator.");
                Assert.DoesNotContain ("(int)e.Delta", host.Source, StringComparison.Ordinal);
            });
        }

        private static string RepoRoot ()
        {
            for (var dir = new DirectoryInfo (AppContext.BaseDirectory); dir is not null; dir = dir.Parent) {
                if (File.Exists (Path.Combine (dir.FullName, "Majorsilence.Forms.slnx")))
                    return dir.FullName;
            }

            throw new InvalidOperationException ($"could not locate the repository from {AppContext.BaseDirectory}");
        }
    }
}
