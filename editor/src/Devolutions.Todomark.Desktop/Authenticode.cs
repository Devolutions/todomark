namespace Devolutions.Todomark.Desktop;

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

// Windows' own check of a signed file (an .exe or an .msi): the signature is valid and chains to a trusted root, and
// the signer is the expected publisher. What the in-app update runs must pass it.
internal static class Authenticode
{
    public static bool IsSignedBy(string path, string publisher)
    {
        if (!OperatingSystem.IsWindows() || !IsTrusted(path))
        {
            return false;
        }

        try
        {
#pragma warning disable SYSLIB0057 // No other API reads the signer of a signed file.
            using X509Certificate signer = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            using X509Certificate2 certificate = new(signer);
            return Has(certificate.SubjectName, "2.5.4.3", publisher) && Has(certificate.SubjectName, "2.5.4.10", publisher);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // Common name (2.5.4.3) and organization (2.5.4.10) must both be the publisher.
    private static bool Has(X500DistinguishedName name, string oid, string value) =>
        name.EnumerateRelativeDistinguishedNames().Any(part =>
            !part.HasMultipleElements && part.GetSingleElementType().Value == oid
            && string.Equals(part.GetSingleElementValue(), value, StringComparison.Ordinal));

    private static bool IsTrusted(string path)
    {
        IntPtr file = Marshal.StringToHGlobalUni(path);
        IntPtr info = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
        try
        {
            Marshal.StructureToPtr(new FileInfo { Size = (uint)Marshal.SizeOf<FileInfo>(), Path = file }, info, false);
            TrustData data = new()
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UiChoice = 2, // no UI
                RevocationChecks = 1, // the whole chain
                UnionChoice = 1, // a file
                File = info,
                StateAction = 1, // verify
                ProvFlags = 0x80, // revocation of the chain, the root left out
            };
            Guid action = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            int result = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            data.StateAction = 2; // close
            _ = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
            return result == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            Marshal.FreeHGlobal(file);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public uint Size;
        public IntPtr Path;
        public IntPtr Handle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll")]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
}
