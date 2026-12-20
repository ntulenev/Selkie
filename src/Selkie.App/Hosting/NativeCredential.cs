using System.Runtime.InteropServices;

namespace Selkie.App.Hosting;

/// <summary>
/// Unicode CREDENTIALW layout for a Windows generic credential without attributes.
/// </summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NativeCredential
{
    internal uint Flags;
    internal uint Type;
    internal string TargetName;
    internal IntPtr Comment;
    internal System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
    internal int BlobSize;
    internal IntPtr Blob;
    internal uint Persist;
    internal uint AttributeCount;
    internal IntPtr Attributes;
    internal IntPtr TargetAlias;
    internal string UserName;
}
