using System;

namespace Majorsilence.Forms
{
    /// <summary>The name to suggest to a save picker that appends the default extension itself, as Android's does.</summary>
    internal static class SavePickerName
    {
        internal static string? WithoutAppendedExtension (string? suggestedName, string? defaultExtension)
        {
            if (suggestedName is null || string.IsNullOrEmpty (defaultExtension))
                return suggestedName;

            var ending = "." + defaultExtension!.TrimStart ('.');

            // A name that is nothing but the extension stays: an empty suggestion helps nobody.
            return suggestedName.Length > ending.Length && suggestedName.EndsWith (ending, StringComparison.OrdinalIgnoreCase)
                ? suggestedName.Substring (0, suggestedName.Length - ending.Length)
                : suggestedName;
        }
    }
}
