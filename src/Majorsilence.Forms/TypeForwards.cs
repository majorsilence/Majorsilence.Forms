using System.Runtime.CompilerServices;

// Graphics moved to Majorsilence.Forms.Drawing.Common, beside Image and Bitmap. These keep assemblies compiled
// against this one finding it.
[assembly: TypeForwardedTo (typeof (Majorsilence.Forms.Drawing.Graphics))]
