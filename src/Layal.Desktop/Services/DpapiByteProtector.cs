using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Layal.Services;

/// <summary>
/// Encrypts small record payloads for the current Windows user using DPAPI.
/// The optional entropy binds each payload to its database and collection.
/// </summary>
internal static class DpapiByteProtector
{
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        out IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static byte[] Protect(byte[] plaintext, string description, byte[] entropy)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(entropy);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("DPAPI-backed SQLite records are supported only on Windows.");
        if (plaintext.Length == 0)
            throw new ArgumentException("The protected record payload cannot be empty.", nameof(plaintext));

        var input = AllocateBlob(plaintext);
        var entropyBlob = AllocateBlob(entropy);
        var entropyPointer = IntPtr.Zero;
        DataBlob output = default;

        try
        {
            entropyPointer = AllocateBlobPointer(entropyBlob);
            if (!CryptProtectData(
                    ref input,
                    description,
                    entropyPointer,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows DPAPI could not encrypt the SQLite record.");
            }

            return CopyBlob(output);
        }
        finally
        {
            FreeBlob(input);
            FreeBlob(entropyBlob);
            if (entropyPointer != IntPtr.Zero)
                Marshal.FreeHGlobal(entropyPointer);
            FreeOutputBlob(output);
        }
    }

    public static byte[] Unprotect(byte[] ciphertext, byte[] entropy)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(entropy);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("DPAPI-backed SQLite records are supported only on Windows.");
        if (ciphertext.Length == 0)
            throw new ArgumentException("The encrypted SQLite record payload cannot be empty.", nameof(ciphertext));

        var input = AllocateBlob(ciphertext);
        var entropyBlob = AllocateBlob(entropy);
        var entropyPointer = IntPtr.Zero;
        var description = IntPtr.Zero;
        DataBlob output = default;

        try
        {
            entropyPointer = AllocateBlobPointer(entropyBlob);
            if (!CryptUnprotectData(
                    ref input,
                    out description,
                    entropyPointer,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows DPAPI could not decrypt the SQLite record for this Windows user.");
            }

            return CopyBlob(output);
        }
        finally
        {
            FreeBlob(input);
            FreeBlob(entropyBlob);
            if (entropyPointer != IntPtr.Zero)
                Marshal.FreeHGlobal(entropyPointer);
            if (description != IntPtr.Zero)
                LocalFree(description);
            FreeOutputBlob(output);
        }
    }

    private static DataBlob AllocateBlob(byte[] value)
    {
        if (value.Length == 0)
            return default;

        var pointer = Marshal.AllocHGlobal(value.Length);
        try
        {
            Marshal.Copy(value, 0, pointer, value.Length);
            return new DataBlob { Length = value.Length, Data = pointer };
        }
        catch
        {
            Marshal.FreeHGlobal(pointer);
            throw;
        }
    }

    private static IntPtr AllocateBlobPointer(DataBlob blob)
    {
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<DataBlob>());
        Marshal.StructureToPtr(blob, pointer, false);
        return pointer;
    }

    private static byte[] CopyBlob(DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero || blob.Length <= 0)
            throw new CryptographicException("Windows DPAPI returned an empty record payload.");

        var result = new byte[blob.Length];
        Marshal.Copy(blob.Data, result, 0, blob.Length);
        return result;
    }

    private static void FreeBlob(DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero)
            return;

        ZeroMemory(blob.Data, blob.Length);
        Marshal.FreeHGlobal(blob.Data);
    }

    private static void FreeOutputBlob(DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero)
            return;

        ZeroMemory(blob.Data, blob.Length);
        LocalFree(blob.Data);
    }

    private static void ZeroMemory(IntPtr pointer, int length)
    {
        if (pointer == IntPtr.Zero || length <= 0)
            return;

        var zeros = new byte[Math.Min(length, 64 * 1024)];
        var offset = 0;
        while (offset < length)
        {
            var count = Math.Min(zeros.Length, length - offset);
            Marshal.Copy(zeros, 0, IntPtr.Add(pointer, offset), count);
            offset += count;
        }
        CryptographicOperations.ZeroMemory(zeros);
    }
}
