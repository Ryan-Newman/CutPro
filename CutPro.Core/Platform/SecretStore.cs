using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CutPro;

/// <summary>Picks DPAPI on Windows and an AES-GCM file key on macOS / Linux (Keychain comes with the Mac beta).</summary>
public static class SecretStore
{
    public static ISecretStore Create() =>
        OperatingSystem.IsWindows() ? new DpapiSecretStore() : new FileSecretStore();

    public static int SelfCheck(Action<string, bool, string> check) => FileSecretStore.SelfCheck(check);
}

/// <summary>Windows DPAPI (CryptProtectData, current user). Same bytes as the shipping WPF accounts file.</summary>
public sealed class DpapiSecretStore : ISecretStore
{
    public string Backend => "dpapi";

    [StructLayout(LayoutKind.Sequential)]
    struct Blob { public int Size; public IntPtr Data; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr p);

    public byte[] Protect(byte[] plaintext) => Run(plaintext, true);
    public byte[] Unprotect(byte[] ciphertext) => Run(ciphertext, false);

    static byte[] Run(byte[] data, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI is Windows-only.");
        var inB = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(1, data.Length)) };
        try
        {
            Marshal.Copy(data, 0, inB.Data, data.Length);
            bool ok = protect
                ? CryptProtectData(ref inB, "CutPro accounts", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var outB)
                : CryptUnprotectData(ref inB, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out outB);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            var r = new byte[outB.Size];
            Marshal.Copy(outB.Data, r, 0, outB.Size);
            LocalFree(outB.Data);
            return r;
        }
        finally { Marshal.FreeHGlobal(inB.Data); }
    }
}

/// <summary>
/// AES-GCM with a 256-bit key stored next to the accounts file (mode 600). Used on Mac and Linux until
/// Keychain / libsecret land. Not a substitute for DPAPI on Windows.
/// </summary>
public sealed class FileSecretStore : ISecretStore
{
    public string Backend => "aes-gcm-file";
    readonly string keyPath;

    public FileSecretStore(string? keyPath = null) =>
        this.keyPath = keyPath ?? Path.Combine(AppPaths.Roaming, "accounts.key");

    public byte[] Protect(byte[] plaintext)
    {
        var key = LoadOrCreateKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plaintext.Length];
        var tag = new byte[16];
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(nonce, plaintext, cipher, tag);
        var packed = new byte[1 + nonce.Length + tag.Length + cipher.Length];
        packed[0] = 1;
        Buffer.BlockCopy(nonce, 0, packed, 1, nonce.Length);
        Buffer.BlockCopy(tag, 0, packed, 1 + nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, packed, 1 + nonce.Length + tag.Length, cipher.Length);
        return packed;
    }

    public byte[] Unprotect(byte[] ciphertext)
    {
        if (ciphertext.Length < 1 + 12 + 16 || ciphertext[0] != 1)
            throw new CryptographicException("Not a V-Edit AES-GCM secret.");
        var key = LoadOrCreateKey();
        var nonce = ciphertext.AsSpan(1, 12);
        var tag = ciphertext.AsSpan(13, 16);
        var cipher = ciphertext.AsSpan(29);
        var plain = new byte[cipher.Length];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    byte[] LoadOrCreateKey()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
        if (File.Exists(keyPath))
        {
            var existing = File.ReadAllBytes(keyPath);
            if (existing.Length == 32) return existing;
        }
        var key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(keyPath, key);
        TryRestrict(keyPath);
        return key;
    }

    static void TryRestrict(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { /* best effort */ }
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        var dir = Path.Combine(Path.GetTempPath(), "vedit-secret-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new FileSecretStore(Path.Combine(dir, "k"));
            var plain = Encoding.UTF8.GetBytes("token-round-trip");
            var packed = store.Protect(plain);
            var back = store.Unprotect(packed);
            One("file secret store round trip", plain.AsSpan().SequenceEqual(back));
            One("file secret store hides plaintext", packed.AsSpan().IndexOf(plain) < 0);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var dpapi = new DpapiSecretStore();
                var plain = Encoding.UTF8.GetBytes("dpapi-round-trip");
                One("DPAPI round trip", plain.AsSpan().SequenceEqual(dpapi.Unprotect(dpapi.Protect(plain))));
            }
            catch (Exception ex) { One("DPAPI round trip", false, ex.Message); }
        }
        return fail;
    }
}
