namespace Majorsilence.Forms.Tests.Fixtures;

// Marker type only, like CompiledResourceFixture: its FullName matches the neutral
// "<RootNamespace>.Fixtures.CultureResourceFixture.resources" in the test assembly, and the sibling
// CultureResourceFixture.fr.resx / .fr-CA.resx compile to the same name with the culture inserted, inside
// the fr/ and fr-CA/ satellite assemblies MSBuild writes beside it. A key overridden in both satellites
// (label1.Text), one only in fr (button1.Text, button1.Size) and one only in the neutral file
// (button1.TabIndex) cover each step of the parent-chain fallback.
public sealed class CultureResourceFixture
{
}
