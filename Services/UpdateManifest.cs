using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace WinSmoothPro.Services;

public sealed record UpdateInfo(Version Version, string FileName, string Sha256, long Size)
{
    public Uri DownloadUri => new($"https://github.com/Vorkode/WinSmoothPro/releases/download/v{Version}/{FileName}");
}

public static class UpdateManifest
{
    private const long MaxDownloadBytes = 300L * 1024 * 1024;

    /// <summary>Returns the newer version for this edition, or null when there is none.</summary>
    public static UpdateInfo? Read(byte[] manifest, string signature, IReadOnlyList<string> publicKeys, string edition, Version currentVersion)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signature);

        ArgumentNullException.ThrowIfNull(publicKeys);
        byte[] signed = Convert.FromBase64String(signature.Trim());
        if (!publicKeys.Any(pem => IsSignedBy(pem, manifest, signed)))
        {
            throw new CryptographicException("The update list signature is not valid.");
        }

        using JsonDocument document = JsonDocument.Parse(manifest);
        JsonElement root = document.RootElement;
        if (!Version.TryParse(root.GetProperty("version").GetString(), out Version? version) || version.Build < 0 || version.Revision >= 0)
        {
            throw new InvalidDataException("The update list has no valid version.");
        }

        if (version <= currentVersion)
        {
            return null;
        }

        JsonElement file = root.GetProperty("files").GetProperty(edition);
        string? name = file.GetProperty("name").GetString();
        string? sha256 = file.GetProperty("sha256").GetString();
        long size = file.GetProperty("size").GetInt64();

        if (name is null || !IsExpectedName(name, version, edition) || sha256 is not { Length: 64 } || size <= 0 || size > MaxDownloadBytes)
        {
            throw new InvalidDataException("The update list entry is not valid.");
        }

        return new UpdateInfo(version, name, sha256, size);
    }

    private static bool IsSignedBy(string publicKeyPem, byte[] manifest, byte[] signature)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKeyPem);
        return key.VerifyData(manifest, signature, HashAlgorithmName.SHA256);
    }

    // v1.4.x releases list the long name, because v1.3.x accepts nothing else. Later releases list the short one.
    private static bool IsExpectedName(string name, Version version, string edition) =>
        name.Equals($"WinSmooth-{edition}.exe", StringComparison.OrdinalIgnoreCase) ||
        name == $"WinSmoothPro-v{version}-win-x64-{edition}.exe";
}
