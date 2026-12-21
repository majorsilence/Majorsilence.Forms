using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using Majorsilence.Forms.Tests.Fixtures;
using Xunit;

namespace Majorsilence.Forms.Tests;

// ComponentResourceManager must consult the satellite assemblies for the UI culture the way
// System.ComponentModel.ComponentResourceManager does (dotnet/winforms
// src/System.Windows.Forms/src/System/ComponentModel/ComponentResourceManager.cs): ApplyResources
// merges neutral -> fr -> fr-CA with the more specific culture winning, and GetString/GetObject follow
// ResourceManager's parent-chain fallback. Reported by a consumer whose designer ships .fr and .ru-RU
// satellites: every French or Russian user saw the English resources.
//
// Every test sets CultureInfo.CurrentUICulture and restores it. The assembly disables xunit
// parallelization (AssemblyInfo.cs), so no culture-sensitive test runs alongside these.
public class ComponentResourceManagerCultureTests
{
    [Fact]
    public void The_fixture_satellite_assemblies_were_built ()
    {
        // Guards the other tests: without these, every assertion below would be testing nothing.
        Assert.True (File.Exists (Path.Combine (AppContext.BaseDirectory, "fr", "Majorsilence.Forms.Tests.resources.dll")));
        Assert.True (File.Exists (Path.Combine (AppContext.BaseDirectory, "fr-CA", "Majorsilence.Forms.Tests.resources.dll")));
    }

    [Fact]
    public void ApplyResources_uses_the_current_UI_culture ()
    {
        WithUICulture ("fr", () => {
            var button = new Button ();
            new ComponentResourceManager (typeof (CultureResourceFixture)).ApplyResources (button, "button1");

            Assert.Equal ("Enregistrer", button.Text);
            Assert.Equal (new Size (110, 23), button.Size);
            Assert.Equal (3, button.TabIndex);   // neutral only
        });
    }

    [Fact]
    public void ApplyResources_merges_the_parent_chain_most_specific_culture_winning ()
    {
        WithUICulture ("fr-CA", () => {
            var resources = new ComponentResourceManager (typeof (CultureResourceFixture));
            var button = new Button ();
            var label = new Label ();

            resources.ApplyResources (button, "button1");
            resources.ApplyResources (label, "label1");

            Assert.Equal ("Couleur (Canada)", label.Text);   // overridden in fr-CA
            Assert.Equal ("Enregistrer", button.Text);         // overridden only in fr
            Assert.Equal (new Size (110, 23), button.Size);    // overridden only in fr
            Assert.Equal (3, button.TabIndex);                  // neutral only
        });
    }

    [Fact]
    public void ApplyResources_with_an_explicit_culture_ignores_the_current_UI_culture ()
    {
        WithUICulture ("en-US", () => {
            var resources = new ComponentResourceManager (typeof (CultureResourceFixture));
            var label = new Label ();
            var form = new Form ();

            resources.ApplyResources (label, "label1", new CultureInfo ("fr-CA"));
            resources.ApplyResources (form, "$this", new CultureInfo ("fr"));

            Assert.Equal ("Couleur (Canada)", label.Text);
            Assert.Equal ("Paramètres", form.Text);

            // And the same manager still answers the current (English) culture afterwards.
            var english = new Label ();
            resources.ApplyResources (english, "label1");
            Assert.Equal ("Colour", english.Text);
        });
    }

    [Fact]
    public void GetString_and_GetObject_fall_back_through_the_satellite_chain ()
    {
        WithUICulture ("fr-CA", () => {
            var resources = new ComponentResourceManager (typeof (CultureResourceFixture));

            Assert.Equal ("Couleur (Canada)", resources.GetString ("label1.Text"));
            Assert.Equal ("Enregistrer", resources.GetString ("button1.Text"));
            Assert.Equal (new Size (110, 23), resources.GetObject ("button1.Size"));
            Assert.Equal (3, resources.GetObject ("button1.TabIndex"));
            Assert.Null (resources.GetString ("no.such.key"));
        });
    }

    [Fact]
    public void GetString_and_GetObject_with_an_explicit_culture_use_that_culture ()
    {
        WithUICulture ("en-US", () => {
            var resources = new ComponentResourceManager (typeof (CultureResourceFixture));

            Assert.Equal ("Couleur", resources.GetString ("label1.Text", new CultureInfo ("fr")));
            Assert.Equal ("Couleur (Canada)", resources.GetString ("label1.Text", new CultureInfo ("fr-CA")));
            Assert.Equal (new Size (110, 23), resources.GetObject ("button1.Size", new CultureInfo ("fr-CA")));
            Assert.Equal ("Colour", resources.GetString ("label1.Text", CultureInfo.InvariantCulture));
            Assert.Equal ("Colour", resources.GetString ("label1.Text"));
        });
    }

    [Fact]
    public void A_culture_without_a_satellite_falls_back_to_the_neutral_resources ()
    {
        WithUICulture ("ja-JP", () => {
            var resources = new ComponentResourceManager (typeof (CultureResourceFixture));
            var button = new Button ();

            resources.ApplyResources (button, "button1");

            Assert.Equal ("Save", button.Text);
            Assert.Equal (new Size (75, 23), button.Size);
            Assert.Equal ("Colour", resources.GetString ("label1.Text"));
            Assert.Equal ("Colour", resources.GetString ("label1.Text", new CultureInfo ("ru-RU")));
        });
    }

    [Fact]
    public void Managers_built_from_resx_xml_are_unaffected_by_the_UI_culture ()
    {
        // No assembly, so no satellites: the XML is the only source whatever the culture.
        WithUICulture ("fr", () => {
            var resources = ComponentResourceManager.FromXml ("""
                <root><data name="button1.Text" xml:space="preserve"><value>Save</value></data></root>
                """);
            var button = new Button ();

            resources.ApplyResources (button, "button1");

            Assert.Equal ("Save", button.Text);
            Assert.Equal ("Save", resources.GetString ("button1.Text", new CultureInfo ("fr-CA")));
        });
    }

    private static void WithUICulture (string name, Action body)
    {
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo (name);
        try { body (); }
        finally { CultureInfo.CurrentUICulture = original; }
    }
}
