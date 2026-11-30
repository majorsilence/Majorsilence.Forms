namespace Majorsilence.Forms.Backends
{
    /// <summary>
    /// A window host that is an overlay inside a single-view application: a dialog or second form drawn over the
    /// main one. Unlike the root view it has something to caption and close, so a bordered <see cref="Form"/> keeps
    /// its title bar there.
    /// </summary>
    internal interface IOverlayWindowBackend
    {
        bool IsOverlay { get; }
    }
}
