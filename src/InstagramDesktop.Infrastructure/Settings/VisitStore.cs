using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>Keeps the last visit in a file that only this Windows user can read. It holds messages, so it is never written as plain text.</summary>
public sealed class VisitStore(string path)
{
    /// <summary>The last visit, or null if there is none that can be read.</summary>
    public LastVisit? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<LastVisit>(Crypt(File.ReadAllBytes(path), CryptUnprotectData)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            Trace.TraceWarning($"The last visit could not be read: {ex.GetType().Name}");
            return null;
        }
    }

    public void Save(LastVisit visit)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Crypt(JsonSerializer.SerializeToUtf8Bytes(visit), CryptProtectData));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Trace.TraceWarning($"The last visit could not be kept: {ex.GetType().Name}");
        }
    }

    public void Delete()
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"The last visit could not be deleted: {ex.GetType().Name}");
        }
    }

    private static byte[] Crypt(byte[] data, CryptFunction function)
    {
        var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = data.Length, Data = pinned.AddrOfPinnedObject() };

            // Never ask the user anything.
            if (!function(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var output))
            {
                throw new CryptographicException(Marshal.GetLastPInvokeError());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            LocalFree(output.Data);
            return result;
        }
        finally
        {
            pinned.Free();
        }
    }

    private delegate bool CryptFunction(ref Blob input, IntPtr text, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob input, IntPtr text, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr text, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
