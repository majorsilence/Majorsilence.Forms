using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Majorsilence.Forms.Backends;

namespace Majorsilence.Forms.Gtk4
{
    /// <summary>
    /// The open, save and folder pickers on <c>Gtk.FileDialog</c> (GTK 4.10+), shared by the window host and the
    /// embedded presenter. GTK picks the implementation: its own dialog on a desktop session, the XDG desktop portal's
    /// (the desktop's native dialog) where it decides to use portals, which it always does inside Flatpak and Snap.
    /// </summary>
    /// <remarks>
    /// Each dialog is modal to the parent window where there is one, and completes on the GLib main loop, which
    /// the backend's modal loop keeps iterating while a synchronous <c>ShowDialog</c> waits. A dismissed dialog is a
    /// cancel (no path), as WinForms' is.
    /// </remarks>
    internal static class Gtk4FileDialogs
    {
        public static async Task<string[]> Open (global::Gtk.Window? parent, OpenFileRequest request)
        {
            if (Create (request.Title, request.InitialDirectory, request.Filters, request.FilterIndex) is not { } dialog)
                return Array.Empty<string> ();

            try {
                if (!request.AllowMultiple)
                    return Path (await dialog.OpenAsync (parent!)) is { } path ? new[] { path } : Array.Empty<string> ();

                if (await dialog.OpenMultipleAsync (parent!) is not { } chosen)
                    return Array.Empty<string> ();
                var paths = new List<string> ();
                for (uint i = 0; i < chosen.GetNItems (); i++)
                    if (chosen.GetObject (i) is Gio.File file && Path (file) is { } path)
                        paths.Add (path);
                return paths.ToArray ();
            } catch (GLib.GException ex) {
                Report ("open", ex);
                return Array.Empty<string> ();
            }
        }

        public static async Task<string?> Save (global::Gtk.Window? parent, SaveFileRequest request)
        {
            // FileDialog.FileName may already be a path: start in its folder, suggesting its name.
            var initialDirectory = request.InitialDirectory;
            var name = request.SuggestedFileName;
            if (name is not null && System.IO.Path.IsPathRooted (name)) {
                initialDirectory = System.IO.Path.GetDirectoryName (name) ?? initialDirectory;
                name = System.IO.Path.GetFileName (name);
            }

            if (Create (request.Title, initialDirectory, request.Filters, request.FilterIndex) is not { } dialog)
                return null;

            if (!string.IsNullOrEmpty (name))
                dialog.SetInitialName (name);

            try {
                // The extension, when the name has none, is FileDialog's to add (AddExtension, from the chosen filter
                // or DefaultExt), as for every backend.
                return Path (await dialog.SaveAsync (parent!));
            } catch (GLib.GException ex) {
                Report ("save", ex);
                return null;
            }
        }

        public static async Task<string?> OpenFolder (global::Gtk.Window? parent, FolderDialogRequest request)
        {
            if (Create (request.Title, request.InitialDirectory, Array.Empty<FileDialogFilter> (), 0) is not { } dialog)
                return null;

            try {
                return Path (await dialog.SelectFolderAsync (parent!));
            } catch (GLib.GException ex) {
                Report ("folder", ex);
                return null;
            }
        }

        private static global::Gtk.FileDialog? Create (string? title, string? initialDirectory, IReadOnlyList<FileDialogFilter> filters, int filterIndex)
        {
            global::Gtk.FileDialog dialog;
            try {
                dialog = global::Gtk.FileDialog.New ();
            } catch (EntryPointNotFoundException) {
                // GTK older than 4.10 has no GtkFileDialog. Said once per process, so the missing picker is not silent.
                if (!warned_no_dialog) {
                    warned_no_dialog = true;
                    Console.Error.WriteLine ("[MF] Gtk4: file dialogs need GTK 4.10 or later; every file dialog is cancelled.");
                }
                return null;
            }

            dialog.SetModal (true);
            if (!string.IsNullOrEmpty (title))
                dialog.SetTitle (title);
            if (!string.IsNullOrEmpty (initialDirectory) && Directory.Exists (initialDirectory))
                dialog.SetInitialFolder (Gio.FileHelper.NewForPath (initialDirectory));

            if (filters.Count > 0) {
                var store = Gio.ListStore.New (global::Gtk.FileFilter.GetGType ());
                global::Gtk.FileFilter? selected = null;

                for (var i = 0; i < filters.Count; i++) {
                    var filter = ToGtk (filters[i]);
                    store.Append (filter);
                    // FilterIndex is one-based, as in WinForms; the filter it names is the one the dialog opens on (SVC-24).
                    if (i == filterIndex - 1)
                        selected = filter;
                }

                dialog.SetFilters (store);
                if (selected is not null)
                    dialog.SetDefaultFilter (selected);
            }

            return dialog;
        }

        // A WinForms pattern list ("*.png;*.jpg", "*.*") as a GTK filter. "*.ext" becomes a suffix, which GTK matches
        // case-insensitively as Windows does (a GTK glob is case-sensitive); "*.*" and "*" match every file, as in
        // WinForms (the glob "*.*" would leave out names with no dot); anything else stays a glob.
        internal static global::Gtk.FileFilter ToGtk (FileDialogFilter source)
        {
            var filter = global::Gtk.FileFilter.New ();
            filter.SetName (source.Name);

            foreach (var raw in source.Patterns) {
                var pattern = raw.Trim ();
                if (pattern.Length == 0)
                    continue;

                if (pattern is "*" or "*.*")
                    filter.AddPattern ("*");
                else if (pattern.StartsWith ("*.", StringComparison.Ordinal) && pattern.IndexOfAny (glob_characters, 2) < 0)
                    filter.AddSuffix (pattern.Substring (2));
                else
                    filter.AddPattern (pattern);
            }

            return filter;
        }

        private static readonly char[] glob_characters = { '*', '?', '[' };

        private static bool warned_no_dialog;

        // A file with no local path (a remote location GVfs does not mount) cannot be handed back as a path.
        private static string? Path (Gio.File? file) => file?.GetPath ();

        // A dismissed dialog is the user's cancel; anything else is reported, then treated as a cancel too.
        private static void Report (string kind, GLib.GException ex)
        {
            if (!ex.Message.Contains ("dismissed", StringComparison.OrdinalIgnoreCase) && !ex.Message.Contains ("cancel", StringComparison.OrdinalIgnoreCase))
                Console.Error.WriteLine ($"[MF] Gtk4 {kind} dialog failed: {ex.Message}");
        }
    }
}
