using System.ComponentModel;
using System.Runtime.InteropServices;
using Selkie.Abstractions;

namespace Selkie.App.Hosting;

/// <summary>
/// Stores plugin tokens under isolated names in the current user's Windows Credential Manager.
/// </summary>
internal sealed class WindowsCredentials : ICredentialStore
{
    /// <inheritdoc/>
    public string? Read(Guid key)
    {
        if (!CredReadW(Target(key), GENERIC, 0, out var pointer))
        {
            MissingOrThrow();
            return null;
        }
        try
        {
            var value = Marshal.PtrToStructure<NativeCredential>(pointer);
            return Marshal.PtrToStringUni(value.Blob, value.BlobSize / sizeof(char));
        }
        finally { CredFree(pointer); }
    }

    /// <inheritdoc/>
    public void Store(Guid key, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        if (secret.Contains('\0')) throw new ArgumentException("Unexpected null character.");
        var value = new NativeCredential
        {
            TargetName = Target(key), Type = GENERIC, Persist = LOCAL_MACHINE, UserName = "Selkie",
            BlobSize = checked(secret.Length * sizeof(char)), Blob = Marshal.StringToCoTaskMemUni(secret)
        };
        try
        {
            if (!CredWriteW(ref value, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(value.Blob); }
    }

    /// <inheritdoc/>
    public void Forget(Guid key)
    {
        if (!CredDeleteW(Target(key), GENERIC, 0)) MissingOrThrow();
    }

    private static string Target(Guid key) => key != Guid.Empty ? $"Selkie/Providers/{key:N}" :
        throw new ArgumentException("Missing provider identifier.");

    private static void MissingOrThrow()
    {
        var error = Marshal.GetLastWin32Error();
        if (error != NOT_FOUND) throw new Win32Exception(error);
    }

    [DllImport(LIBRARY, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredWriteW(ref NativeCredential value, uint flags);

    [DllImport(LIBRARY, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredReadW(string name, uint type, uint flags, out IntPtr pointer);

    [DllImport(LIBRARY, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredDeleteW(string name, uint type, uint flags);

    [DllImport(LIBRARY)]
    private static extern void CredFree(IntPtr pointer);

    private const string LIBRARY = "advapi32.dll";
    private const uint GENERIC = 1;
    private const uint LOCAL_MACHINE = 2;
    private const int NOT_FOUND = 1168;
}
