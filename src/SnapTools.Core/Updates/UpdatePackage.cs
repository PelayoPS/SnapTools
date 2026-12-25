using System.Security.Cryptography;
using System.Text;

namespace SnapTools.Core.Updates;

/// <summary>
/// El instalador que se publica con cada versión y su firma (<c>.sig</c>), que hace packaging/sign-update.ps1 con una
/// clave que solo tiene quien publica. La firma cubre también la versión: un instalador antiguo, aunque sea
/// auténtico, no pasa por uno nuevo.
/// </summary>
public static class UpdatePackage
{
    public const string SignatureExtension = ".sig";

    public static string InstallerName(ReleaseVersion version) => $"SnapTools-{version}-setup-win-x64.exe";

    /// <param name="publicKey">Clave ECDSA P-256 (SubjectPublicKeyInfo) en Base64: la de packaging/update-key.pub.</param>
    /// <param name="sha256">El del instalador descargado.</param>
    /// <param name="signature">El contenido del archivo <c>.sig</c>: la firma en Base64.</param>
    public static bool IsTrusted(string publicKey, ReleaseVersion version, ReadOnlySpan<byte> sha256, string signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(SignedText(version, sha256), Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>Lo que se firma. Tiene que ser idéntico en packaging/sign-update.ps1.</summary>
    internal static byte[] SignedText(ReleaseVersion version, ReadOnlySpan<byte> sha256) =>
        Encoding.UTF8.GetBytes($"SnapTools update\n{version}\n{Convert.ToHexStringLower(sha256)}\n");
}
