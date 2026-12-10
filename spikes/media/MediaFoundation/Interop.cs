using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace MediaFoundationSpike;

// Values from mfmediaengine.idl (mingw-w64) and the Win32 documentation. Only the slots the spike calls have real
// signatures; the rest are placeholders that hold the vtable order and are never called.

[GeneratedComInterface, Guid ("2cd2d921-c447-44a7-a13c-4adabfc247e3")]
internal partial interface IMFAttributes
{
    void GetItem (); void GetItemType (); void CompareItem (); void Compare (); void GetUINT32 (); void GetUINT64 ();
    void GetDouble (); void GetGUID (); void GetStringLength (); void GetString (); void GetAllocatedString ();
    void GetBlobSize (); void GetBlob (); void GetAllocatedBlob (); void GetUnknown (); void SetItem ();
    void DeleteItem (); void DeleteAllItems ();
    void SetUINT32 (in Guid key, uint value);
    void SetUINT64 (); void SetDouble (); void SetGUID (); void SetString (); void SetBlob ();
    void SetUnknown (in Guid key, nint unknown);
}

[GeneratedComInterface, Guid ("eb533d5d-2db6-40f8-97a9-494692014f07")]
internal partial interface IMFDXGIDeviceManager
{
    void CloseDeviceHandle (); void GetVideoService (); void LockDevice (); void OpenDeviceHandle ();
    void ResetDevice (nint device, uint token);
}

[GeneratedComInterface, Guid ("9b7e4e00-342c-4106-a19f-4f2704f689f0")]
internal partial interface ID3D10Multithread
{
    void Enter (); void Leave ();
    [PreserveSig] int SetMultithreadProtected (int protect);
}

[GeneratedComInterface, Guid ("4d645ace-26aa-4688-9be1-df3516990b93")]
internal partial interface IMFMediaEngineClassFactory
{
    void CreateInstance (uint flags, IMFAttributes attributes, out nint engine);
}

[GeneratedComInterface, Guid ("fee7c112-e776-42b5-9bbf-0048524e2bd5")]
internal partial interface IMFMediaEngineNotify
{
    void EventNotify (uint mediaEvent, nint param1, uint param2);
}

[StructLayout (LayoutKind.Sequential)]
internal struct RECT { public int Left, Top, Right, Bottom; }

[GeneratedComInterface, Guid ("98a1b0bb-03eb-4935-ae7c-93c1fa0e1c93")]
internal partial interface IMFMediaEngine
{
    [PreserveSig] int GetError (out nint error);
    void SetErrorCode ();
    void SetSourceElements ();
    void SetSource (nint bstrUrl);
    void GetCurrentSource ();
    [PreserveSig] ushort GetNetworkState ();
    void GetPreload ();
    void SetPreload ();
    void GetBuffered ();
    void Load ();
    void CanPlayType (nint bstrType, out int answer);
    [PreserveSig] ushort GetReadyState ();
    [PreserveSig] int IsSeeking ();
    [PreserveSig] double GetCurrentTime ();
    void SetCurrentTime (double seconds);
    [PreserveSig] double GetStartTime ();
    [PreserveSig] double GetDuration ();
    [PreserveSig] int IsPaused ();
    [PreserveSig] double GetDefaultPlaybackRate ();
    void SetDefaultPlaybackRate (double rate);
    [PreserveSig] double GetPlaybackRate ();
    void SetPlaybackRate (double rate);
    void GetPlayed ();
    void GetSeekable ();
    [PreserveSig] int IsEnded ();
    [PreserveSig] int GetAutoPlay ();
    void SetAutoPlay (int autoPlay);
    [PreserveSig] int GetLoop ();
    void SetLoop (int loop);
    void Play ();
    void Pause ();
    [PreserveSig] int GetMuted ();
    void SetMuted (int muted);
    [PreserveSig] double GetVolume ();
    void SetVolume (double volume);
    [PreserveSig] int HasVideo ();
    [PreserveSig] int HasAudio ();
    void GetNativeVideoSize (out uint width, out uint height);
    void GetVideoAspectRatio (out uint x, out uint y);
    void Shutdown ();
    [PreserveSig] int TransferVideoFrame (nint destination, nint source, in RECT target, nint borderColor);
    [PreserveSig] int OnVideoStreamTick (out long presentationTime);
}

[GeneratedComInterface, Guid ("83015ead-b1e6-40d0-a98a-37145ffe1ad1")]
internal partial interface IMFMediaEngineEx : IMFMediaEngine
{
    void SetSourceFromByteStream (nint byteStream, nint bstrUrl);
}

[GeneratedComInterface, Guid ("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
internal partial interface IWICImagingFactory
{
    void CreateDecoderFromFilename (); void CreateDecoderFromStream (); void CreateDecoderFromFileHandle ();
    void CreateComponentInfo (); void CreateDecoder (); void CreateEncoder (); void CreatePalette ();
    void CreateFormatConverter (); void CreateBitmapScaler (); void CreateBitmapClipper ();
    void CreateBitmapFlipRotator (); void CreateStream (); void CreateColorContext (); void CreateColorTransformer ();
    void CreateBitmap (uint width, uint height, in Guid pixelFormat, int cacheOption, out nint bitmap);
}

[GeneratedComInterface, Guid ("00000121-a8f2-4877-ba0a-fd2b6645fb94")]
internal partial interface IWICBitmap
{
    void GetSize (); void GetPixelFormat (); void GetResolution (); void CopyPalette (); void CopyPixels ();
    // A raw pointer, so it can be wrapped as a unique instance: the lock has to be released at once, and the
    // wrapper the generator makes for an out interface cannot be released by hand.
    void Lock (in RECT area, uint flags, out nint bitmapLock);   // area is a WICRect: X, Y, Width, Height
}

[GeneratedComInterface, Guid ("00000123-a8f2-4877-ba0a-fd2b6645fb94")]
internal partial interface IWICBitmapLock
{
    void GetSize (out uint width, out uint height);
    void GetStride (out uint stride);
    void GetDataPointer (out uint size, out nint data);
}

internal static partial class Native
{
    public static readonly StrategyBasedComWrappers Com = new ();

    public static readonly Guid ClsidMediaEngineClassFactory = new ("b44392da-499b-446b-a4cb-005fead0e6d5");
    public static readonly Guid ClsidWicImagingFactory = new ("cacaf262-9370-4615-a13b-9f5539da4c0a");
    public static readonly Guid MediaEngineCallback = new ("c60381b8-83a4-41f8-a3d0-de05076849a9");
    public static readonly Guid MediaEngineVideoOutputFormat = new ("5066893c-8cf9-42bc-8b8a-472212e52726");
    public static readonly Guid PixelFormat32bppBGRA = new ("6fddc324-4e03-4bfe-b185-3d77768dc90f");
    public const uint DxgiFormatB8G8R8A8Unorm = 87;
    public const uint MfVersion = 0x00020070;

    public static T Create<T> (Guid clsid) where T : class
    {
        var iid = typeof (T).GUID;
        Marshal.ThrowExceptionForHR (CoCreateInstance (clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, iid, out var pointer));
        return Wrap<T> (pointer);
    }

    // Takes over the caller's reference.
    public static T Wrap<T> (nint pointer) where T : class
    {
        var wrapper = (T) Com.GetOrCreateObjectForComInstance (pointer, CreateObjectFlags.UniqueInstance);
        Marshal.Release (pointer);
        return wrapper;
    }

    public static void Release (object? wrapper) => (wrapper as ComObject)?.FinalRelease ();

    [LibraryImport ("ole32.dll")]
    public static partial int CoCreateInstance (in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport ("mfplat.dll")]
    public static partial int MFStartup (uint version, uint flags);

    [LibraryImport ("mfplat.dll")]
    public static partial int MFCreateAttributes (out nint attributes, uint initialSize);

    [LibraryImport ("mfplat.dll")]
    public static partial int MFCreateMFByteStreamOnStream (nint stream, out nint byteStream);

    public static readonly Guid MediaEngineDxgiManager = new ("065702da-1094-486d-8617-ee7cc4ee4648");

    [LibraryImport ("d3d11.dll")]
    public static partial int D3D11CreateDevice (nint adapter, int driverType, nint software, uint flags, nint levels, uint levelCount, uint sdkVersion, out nint device, out int level, out nint context);

    [LibraryImport ("mfplat.dll")]
    public static partial int MFCreateDXGIDeviceManager (out uint token, out nint manager);

    [LibraryImport ("winmm.dll")]
    public static partial uint waveOutGetNumDevs ();

    [LibraryImport ("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint LoadLibraryExW (string file, nint reserved, uint flags);

    [LibraryImport ("kernel32.dll")]
    private static unsafe partial uint FormatMessageW (uint flags, nint source, uint id, uint language, char* buffer, uint size, nint arguments);

    /// <summary>The text Media Foundation ships for its own HRESULTs.</summary>
    public static unsafe string Describe (int hresult)
    {
        var module = LoadLibraryExW ("mferror.dll", 0, 2 /* LOAD_LIBRARY_AS_DATAFILE */);
        var text = stackalloc char[512];
        var length = FormatMessageW (0x800 | 0x1000 | 0x200 /* HMODULE | SYSTEM | IGNORE_INSERTS */, module, unchecked((uint) hresult), 0, text, 512, 0);
        return new string (text, 0, (int) length).Trim ();
    }

    [LibraryImport ("shlwapi.dll")]
    public static partial nint SHCreateMemStream (ReadOnlySpan<byte> data, uint length);
}
