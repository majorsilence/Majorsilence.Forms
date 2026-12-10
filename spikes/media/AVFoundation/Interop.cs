using System.Runtime.InteropServices;

namespace AVFoundationSpike;

// CoreMedia's CMTime: 24 bytes, which is what makes returning it architecture-dependent (see ObjC.SendTime).
[StructLayout (LayoutKind.Sequential)]
internal struct CMTime
{
    public long Value;
    public int Timescale;
    public uint Flags;
    public long Epoch;

    private const uint Valid = 1;
    private const uint Indefinite = 16;

    public static readonly CMTime Zero = new () { Timescale = 1, Flags = Valid };

    public static CMTime FromSeconds (double seconds) => new () { Value = (long) Math.Round (seconds * 60000), Timescale = 60000, Flags = Valid };

    public readonly bool IsNumeric => (Flags & Valid) != 0 && (Flags & (Indefinite | 4 | 8)) == 0 && Timescale != 0;

    public readonly double Seconds => IsNumeric ? Value / (double) Timescale : double.NaN;
}

[StructLayout (LayoutKind.Sequential)]
internal struct CGSize
{
    public double Width;
    public double Height;
}

[StructLayout (LayoutKind.Sequential)]
internal struct CGAffineTransform
{
    public double A, B, C, D, Tx, Ty;

    public override readonly string ToString () => $"[{A:0.#} {B:0.#} {C:0.#} {D:0.#} {Tx:0.#} {Ty:0.#}]";
}

// The Objective-C runtime, called directly: no net*-macos row, no bindings, no blocks and no delegates.
internal static partial class ObjC
{
    private const string Library = "/usr/lib/libobjc.A.dylib";

    // Structures larger than 16 bytes come back through a hidden pointer. On x64 that is a different entry point
    // (objc_msgSend_stret); arm64 has no such symbol and plain objc_msgSend does it. The wrong one crashes.
    private static readonly bool stret = RuntimeInformation.ProcessArchitecture == Architecture.X64;

    [LibraryImport (Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint objc_getClass (string name);

    [LibraryImport (Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint sel_registerName (string name);

    [LibraryImport (Library)]
    public static partial nint objc_autoreleasePoolPush ();

    [LibraryImport (Library)]
    public static partial void objc_autoreleasePoolPop (nint pool);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial nint Send (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial nint Send (nint self, nint selector, nint a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial nint Send (nint self, nint selector, nint a, nint b);

    [LibraryImport (Library, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint Send (nint self, nint selector, string a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial nint Send (nint self, nint selector, uint a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector, nint a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector, nint a, nint b);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector, float a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector, byte a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial void SendVoid (nint self, nint selector, CMTime a, CMTime b, CMTime c);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial float SendFloat (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial byte SendBool (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial byte SendBool (nint self, nint selector, CMTime a);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial nint Send (nint self, nint selector, CMTime a, nint b);

    // 16 bytes of doubles: in registers on both architectures, so never _stret.
    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    public static partial CGSize SendSize (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    private static partial CMTime SendTimeArm64 (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend_stret")]
    private static partial CMTime SendTimeX64 (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend")]
    private static partial CGAffineTransform SendTransformArm64 (nint self, nint selector);

    [LibraryImport (Library, EntryPoint = "objc_msgSend_stret")]
    private static partial CGAffineTransform SendTransformX64 (nint self, nint selector);

    public static CMTime SendTime (nint self, nint selector) => stret ? SendTimeX64 (self, selector) : SendTimeArm64 (self, selector);

    public static CGAffineTransform SendTransform (nint self, nint selector) => stret ? SendTransformX64 (self, selector) : SendTransformArm64 (self, selector);

    /// <summary>An autoreleased NSString.</summary>
    public static nint String (string text) => Send (Class.NSString, Sel.StringWithUtf8String, text);

    public static string? ToManaged (nint ns_string) => ns_string == 0 ? null : Marshal.PtrToStringUTF8 (Send (ns_string, Sel.Utf8String));
}

/// <summary>Every thread that calls Objective-C needs one of these around the calls, or autoreleased objects leak.</summary>
internal readonly ref struct AutoreleasePool
{
    private readonly nint pool;

    public AutoreleasePool () => pool = ObjC.objc_autoreleasePoolPush ();

    public void Dispose () => ObjC.objc_autoreleasePoolPop (pool);
}

internal static class Class
{
    // The classes do not exist until their framework is loaded; nothing links it for a plain net10.0 process.
    public static readonly nint AVFoundation = NativeLibrary.Load ("/System/Library/Frameworks/AVFoundation.framework/AVFoundation");

    public static readonly nint NSString = ObjC.objc_getClass ("NSString");
    public static readonly nint NSUrl = ObjC.objc_getClass ("NSURL");
    public static readonly nint NSNumber = ObjC.objc_getClass ("NSNumber");
    public static readonly nint NSMutableDictionary = ObjC.objc_getClass ("NSMutableDictionary");
    public static readonly nint AVPlayer = ObjC.objc_getClass ("AVPlayer");
    public static readonly nint AVPlayerItem = ObjC.objc_getClass ("AVPlayerItem");
    public static readonly nint AVPlayerItemVideoOutput = ObjC.objc_getClass ("AVPlayerItemVideoOutput");
}

internal static class Sel
{
    public static readonly nint Alloc = ObjC.sel_registerName ("alloc");
    public static readonly nint Release = ObjC.sel_registerName ("release");
    public static readonly nint StringWithUtf8String = ObjC.sel_registerName ("stringWithUTF8String:");
    public static readonly nint Utf8String = ObjC.sel_registerName ("UTF8String");
    public static readonly nint FileUrlWithPath = ObjC.sel_registerName ("fileURLWithPath:");
    public static readonly nint UrlWithString = ObjC.sel_registerName ("URLWithString:");
    public static readonly nint NumberWithUnsignedInt = ObjC.sel_registerName ("numberWithUnsignedInt:");
    public static readonly nint Dictionary = ObjC.sel_registerName ("dictionary");
    public static readonly nint SetObjectForKey = ObjC.sel_registerName ("setObject:forKey:");
    public static readonly nint InitWithUrl = ObjC.sel_registerName ("initWithURL:");
    public static readonly nint InitWithPlayerItem = ObjC.sel_registerName ("initWithPlayerItem:");
    public static readonly nint InitWithPixelBufferAttributes = ObjC.sel_registerName ("initWithPixelBufferAttributes:");
    public static readonly nint AddOutput = ObjC.sel_registerName ("addOutput:");
    public static readonly nint RemoveOutput = ObjC.sel_registerName ("removeOutput:");
    public static readonly nint ReplaceCurrentItem = ObjC.sel_registerName ("replaceCurrentItemWithPlayerItem:");
    public static readonly nint Status = ObjC.sel_registerName ("status");
    public static readonly nint Error = ObjC.sel_registerName ("error");
    public static readonly nint Code = ObjC.sel_registerName ("code");
    public static readonly nint Domain = ObjC.sel_registerName ("domain");
    public static readonly nint LocalizedDescription = ObjC.sel_registerName ("localizedDescription");
    public static readonly nint LocalizedFailureReason = ObjC.sel_registerName ("localizedFailureReason");
    public static readonly nint TimeControlStatus = ObjC.sel_registerName ("timeControlStatus");
    public static readonly nint Play = ObjC.sel_registerName ("play");
    public static readonly nint Pause = ObjC.sel_registerName ("pause");
    public static readonly nint Rate = ObjC.sel_registerName ("rate");
    public static readonly nint SetRate = ObjC.sel_registerName ("setRate:");
    public static readonly nint SetVolume = ObjC.sel_registerName ("setVolume:");
    public static readonly nint SetMuted = ObjC.sel_registerName ("setMuted:");
    public static readonly nint CurrentTime = ObjC.sel_registerName ("currentTime");
    public static readonly nint Duration = ObjC.sel_registerName ("duration");
    public static readonly nint PresentationSize = ObjC.sel_registerName ("presentationSize");
    public static readonly nint SeekToTimeTolerance = ObjC.sel_registerName ("seekToTime:toleranceBefore:toleranceAfter:");
    public static readonly nint HasNewPixelBuffer = ObjC.sel_registerName ("hasNewPixelBufferForItemTime:");
    public static readonly nint CopyPixelBuffer = ObjC.sel_registerName ("copyPixelBufferForItemTime:itemTimeForDisplay:");
    public static readonly nint Asset = ObjC.sel_registerName ("asset");
    public static readonly nint TracksWithMediaType = ObjC.sel_registerName ("tracksWithMediaType:");
    public static readonly nint Count = ObjC.sel_registerName ("count");
    public static readonly nint ObjectAtIndex = ObjC.sel_registerName ("objectAtIndex:");
    public static readonly nint PreferredTransform = ObjC.sel_registerName ("preferredTransform");
    public static readonly nint NaturalSize = ObjC.sel_registerName ("naturalSize");
    public static readonly nint IsPlayable = ObjC.sel_registerName ("isPlayable");
    public static readonly nint IsDecodable = ObjC.sel_registerName ("isDecodable");
}

internal static partial class Native
{
    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public const uint PixelFormat32Bgra = 0x42475241;   // 'BGRA'

    private static readonly nint core_video = NativeLibrary.Load (CoreVideo);
    private static readonly nint core_foundation = NativeLibrary.Load (CoreFoundation);

    // Exported string constants are pointers to the object, so one read gets the NSString.
    public static readonly nint PixelFormatTypeKey = Marshal.ReadIntPtr (NativeLibrary.GetExport (core_video, "kCVPixelBufferPixelFormatTypeKey"));
    public static readonly nint PixelBufferWidthKey = Marshal.ReadIntPtr (NativeLibrary.GetExport (core_video, "kCVPixelBufferWidthKey"));
    public static readonly nint PixelBufferHeightKey = Marshal.ReadIntPtr (NativeLibrary.GetExport (core_video, "kCVPixelBufferHeightKey"));
    public static readonly nint RunLoopDefaultMode = Marshal.ReadIntPtr (NativeLibrary.GetExport (core_foundation, "kCFRunLoopDefaultMode"));

    [LibraryImport (CoreVideo)]
    public static partial int CVPixelBufferLockBaseAddress (nint buffer, ulong flags);

    [LibraryImport (CoreVideo)]
    public static partial int CVPixelBufferUnlockBaseAddress (nint buffer, ulong flags);

    [LibraryImport (CoreVideo)]
    public static partial nint CVPixelBufferGetBaseAddress (nint buffer);

    [LibraryImport (CoreVideo)]
    public static partial nuint CVPixelBufferGetBytesPerRow (nint buffer);

    [LibraryImport (CoreVideo)]
    public static partial nuint CVPixelBufferGetWidth (nint buffer);

    [LibraryImport (CoreVideo)]
    public static partial nuint CVPixelBufferGetHeight (nint buffer);

    [LibraryImport (CoreFoundation)]
    public static partial void CFRelease (nint value);

    [LibraryImport (CoreFoundation)]
    public static partial int CFRunLoopRunInMode (nint mode, double seconds, byte returnAfterSourceHandled);
}
