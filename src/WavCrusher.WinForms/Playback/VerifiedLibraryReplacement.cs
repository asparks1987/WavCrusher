using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace WavCrusher.WinForms.Playback;

internal static class VerifiedLibraryReplacement
{
    private const uint GenericReadAndDelete = 0x80010000;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint FileDispositionInfo = 4;
    private const uint FileAttributeTagInfo = 9;

    public static void RemoveVerifiedSource(string sourcePath, string archivePath, TrackEvidence evidence, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var archive = File.Open(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        RequireMatchingFile(archive, evidence.CompressedBytes, evidence.ArchiveSha256, "The published WavPack file");
        cancellationToken.ThrowIfCancellationRequested();

        // Request an exclusive delete-capable handle only after the compressor and its readers close.
        // Hash and remove through that same handle; never resolve the WAV path again for deletion.
        using var handle = CreateFile(sourcePath, GenericReadAndDelete, 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
            throw FileError("The source WAV could not be locked for removal");
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, out ulong attributesAndTag, sizeof(ulong)))
            throw FileError("The source WAV attributes could not be checked");
        if (((FileAttributes)(uint)attributesAndTag & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("The source is not a regular WAV file. It was not removed.");

        using var source = new FileStream(handle, FileAccess.Read);
        RequireMatchingFile(source, evidence.OriginalBytes, evidence.OriginalSha256, "The source WAV");
        cancellationToken.ThrowIfCancellationRequested();
        if (!SetFileInformationByHandle(handle, FileDispositionInfo, in DeleteFlag, sizeof(byte)))
            throw FileError("The source WAV could not be marked for removal");
    }

    private static readonly byte DeleteFlag = 1;

    private static void RequireMatchingFile(FileStream file, long length, string sha256, string description)
    {
        if (file.Length != length || !Convert.ToHexString(SHA256.HashData(file)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{description} no longer matches its verified length and SHA-256.");
    }

    private static IOException FileError(string message)
    {
        var error = new Win32Exception(Marshal.GetLastPInvokeError());
        return new IOException($"{message}: {error.Message}", error);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(string fileName, uint access, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flags, IntPtr templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, uint informationClass, out ulong information, uint size);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, uint informationClass, in byte information, uint size);
}
