using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

[Serializable] public sealed class NeotoRelease
{
    public string version;
    public int build;
    public int minimumMultiplayerBuild;
    public string url;
    public bool available;
    public long sizeBytes;
    public string sha256;
    public string packageType;
    public string executable;
}
[Serializable] public sealed class NeotoWebRelease { public int build = 1; }
[Serializable] public sealed class NeotoReleaseManifest
{
    public int schemaVersion;
    public NeotoRelease windows;
    public NeotoRelease android;
    public NeotoWebRelease web;
}
[Serializable] public sealed class NeotoSignedRelease
{
    public int schemaVersion;
    public string payload;
    public string signature;
}
[Serializable] public sealed class NeotoOnlineReply
{
    public int schemaVersion;
    public string service;
    public bool online;
    public int webBuild;
}
public static class NeotoReleaseSecurity
{
    public const long MaximumPackageBytes = 4L * 1024 * 1024 * 1024;
    public static bool IsTrustedUrl(string url)
    {
        Uri value;
        return Uri.TryCreate(url, UriKind.Absolute, out value) && value.Scheme == "https" &&
            string.IsNullOrEmpty(value.UserInfo) && value.IsDefaultPort && string.IsNullOrEmpty(value.Fragment) &&
            (value.Host.Equals("hunlee690.github.io", StringComparison.OrdinalIgnoreCase) ||
             value.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && value.AbsolutePath.StartsWith("/hunlee690/", StringComparison.OrdinalIgnoreCase));
    }
    public static string Verify(NeotoSignedRelease envelope, string modulus, string exponent)
    {
        if (envelope == null || envelope.schemaVersion != 1 || string.IsNullOrEmpty(envelope.payload) || envelope.payload.Length > 60000)
            throw new InvalidDataException("Invalid release envelope.");
        byte[] payload = Convert.FromBase64String(envelope.payload);
        byte[] signature = Convert.FromBase64String(envelope.signature);
        using (RSA rsa = RSA.Create())
        {
            rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(modulus), Exponent = Convert.FromBase64String(exponent) });
            if (!rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new InvalidDataException("Release signature did not match.");
        }
        return new UTF8Encoding(false, true).GetString(payload);
    }
    public static bool IsValidPackage(NeotoRelease release, string platform)
    {
        if (release == null || !release.available || release.build < 1 || !IsTrustedUrl(release.url) ||
            release.sizeBytes < 1 || release.sizeBytes > MaximumPackageBytes || !IsHash(release.sha256)) return false;
        string expected = platform == "android" ? "apk" : "zip";
        return release.packageType == expected && new Uri(release.url).AbsolutePath.EndsWith("." + expected, StringComparison.OrdinalIgnoreCase) &&
            (platform != "windows" || release.executable == "Neoto.exe");
    }
    public static bool IsHash(string hash)
    {
        if (hash == null || hash.Length != 64) return false;
        foreach (char c in hash) if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
    public static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path)) using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
    public static bool VerifyFile(string path, NeotoRelease release)
    {
        return File.Exists(path) && new FileInfo(path).Length == release.sizeBytes &&
            HashFile(path).Equals(release.sha256, StringComparison.OrdinalIgnoreCase);
    }
    public static string ContainedPath(string root, string relative)
    {
        if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0)
            throw new InvalidDataException("Invalid package path.");
        foreach (string part in relative.Replace('\\', '/').TrimEnd('/').Split('/'))
        {
            if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" "))
                throw new InvalidDataException("Ambiguous package path.");
            foreach (char c in part) if (c < 32 || "<>\"|?*".IndexOf(c) >= 0) throw new InvalidDataException("Invalid package name.");
        }
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string result = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Package path escapes its root.");
        return result;
    }
}
