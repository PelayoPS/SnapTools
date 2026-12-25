using System.Security.Cryptography;
using Shouldly;
using SnapTools.Core.Updates;
using Xunit;

namespace SnapTools.Core.Tests.Updates;

public sealed class UpdatePackageTests : IDisposable
{
    private static readonly ReleaseVersion s_version = ReleaseVersion.Parse("1.2.0-beta.1")!;
    private static readonly byte[] s_hash = SHA256.HashData("instalador"u8);

    // De usar y tirar: la de verdad la tiene solo quien publica.
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

    private string Sign() => Convert.ToBase64String(_key.SignData(UpdatePackage.SignedText(s_version, s_hash), HashAlgorithmName.SHA256));

    [Fact]
    public void The_signed_installer_is_trusted()
    {
        UpdatePackage.IsTrusted(PublicKey, s_version, s_hash, Sign()).ShouldBeTrue();
        UpdatePackage.IsTrusted(PublicKey, s_version, s_hash, Sign() + "\r\n").ShouldBeTrue("el salto de línea del final no cuenta");
    }

    [Fact]
    public void Another_file_version_or_key_is_not()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        UpdatePackage.IsTrusted(PublicKey, s_version, SHA256.HashData("otro"u8), Sign()).ShouldBeFalse();
        UpdatePackage.IsTrusted(PublicKey, ReleaseVersion.Parse("1.2.0")!, s_hash, Sign()).ShouldBeFalse("un instalador antiguo no vale como nuevo");
        UpdatePackage.IsTrusted(Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()), s_version, s_hash, Sign()).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("AAAA")]
    [InlineData("<html>")]
    public void What_is_not_a_signature_is_rejected(string signature)
    {
        UpdatePackage.IsTrusted(PublicKey, s_version, s_hash, signature).ShouldBeFalse();
        UpdatePackage.IsTrusted(signature, s_version, s_hash, Sign()).ShouldBeFalse("tampoco vale como clave");
    }

    /// <summary>El texto firmado es un acuerdo con sign-update.ps1 y con las versiones ya instaladas: no puede cambiar.</summary>
    [Fact]
    public void The_signed_text_does_not_change() =>
        System.Text.Encoding.UTF8.GetString(UpdatePackage.SignedText(s_version, [0xAB, 0x01])).ShouldBe("SnapTools update\n1.2.0-beta.1\nab01\n");

    [Fact]
    public void The_installer_name_matches_the_published_one() =>
        UpdatePackage.InstallerName(s_version).ShouldBe("SnapTools-1.2.0-beta.1-setup-win-x64.exe");

    public void Dispose() => _key.Dispose();
}
