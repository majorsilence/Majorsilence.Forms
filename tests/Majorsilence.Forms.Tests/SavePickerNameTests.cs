using Xunit;

namespace Majorsilence.Forms.Tests
{
    // Android's save picker appends DefaultExtension to the suggested name whatever the name already ends with:
    // FileName = "untitled.bmp" with DefaultExt = "bmp" offered "untitled.bmp.bmp".
    public class SavePickerNameTests
    {
        [Theory]
        [InlineData ("untitled.bmp", "bmp", "untitled")]
        [InlineData ("untitled.BMP", ".bmp", "untitled")]
        [InlineData ("untitled", "bmp", "untitled")]
        [InlineData ("notes.txt", "bmp", "notes.txt")]
        [InlineData (".bmp", "bmp", ".bmp")]
        [InlineData ("untitled.bmp", null, "untitled.bmp")]
        [InlineData (null, "bmp", null)]
        public void TheExtensionThePickerWillAppend_IsTakenOffTheName (string? name, string? extension, string? expected)
            => Assert.Equal (expected, SavePickerName.WithoutAppendedExtension (name, extension));
    }
}
