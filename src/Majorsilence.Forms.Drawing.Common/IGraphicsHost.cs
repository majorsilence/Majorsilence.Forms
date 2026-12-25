namespace Majorsilence.Forms.Drawing
{
    // What a Graphics needs from the control it was created for. The control itself lives in the Forms assembly.
    internal interface IGraphicsHost
    {
        int Width { get; }
        int Height { get; }
    }
}
