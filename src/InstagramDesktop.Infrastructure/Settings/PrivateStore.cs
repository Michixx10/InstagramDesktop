using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace InstagramDesktop.Infrastructure.Settings;

/// <summary>Keeps something private, such as messages or names, in a file that only this Windows user can read. It is never written as plain text.</summary>
public sealed class PrivateStore<T>(string path)
    where T : class
{
    /// <summary>What was saved last, or null if there is nothing that can be read.</summary>
    public T? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(Dpapi.Unprotect(File.ReadAllBytes(path))) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            Trace.TraceWarning($"{Path.GetFileName(path)} could not be read: {ex.GetType().Name}");
            return null;
        }
    }

    /// <returns>Whether it is kept. If not, what was saved before is still there.</returns>
    public bool Save(T content)
    {
        try
        {
            // Written in place, a full disk would also cost what was there before.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + ".new", Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(content)));
            File.Move(path + ".new", path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Trace.TraceWarning($"{Path.GetFileName(path)} could not be kept: {ex.GetType().Name}");
            return false;
        }
    }

    public void Delete()
    {
        try
        {
            File.Delete(path);
            File.Delete(path + ".new");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"{Path.GetFileName(path)} could not be deleted: {ex.GetType().Name}");
        }
    }
}

/// <summary>Encryption by Windows (DPAPI) that only this user can undo. It is apart because a generic class can't call Windows functions.</summary>
file static class Dpapi
{
    public static byte[] Protect(byte[] data) => Crypt(data, CryptProtectData);

    /// <exception cref="CryptographicException">This user did not encrypt it, or it is damaged.</exception>
    public static byte[] Unprotect(byte[] data) => Crypt(data, CryptUnprotectData);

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
