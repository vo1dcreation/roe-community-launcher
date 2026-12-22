using System.Security.Cryptography;
using ROECommunityLauncher.Services;
using Xunit;

namespace ROECommunityLauncher.Tests;

public class ManifestVerifierTests
{
    private static readonly byte[] Data = System.Text.Encoding.UTF8.GetBytes("{\"files\":[{\"path\":\"a.pak\",\"sha256\":\"00\"}]}");

    // Verify erwartet: SPKI (Base64) und ECDSA-P-256/SHA-256 als IEEE-P1363 (Base64), das ist auch das Standardformat von SignData.
    private static (string Key, string Sig) Sign(ECDsa ecdsa, byte[] data) =>
        (Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo()),
         Convert.ToBase64String(ecdsa.SignData(data, HashAlgorithmName.SHA256)));

    [Fact]
    public void ValidSignature_ReturnsTrue()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (key, sig) = Sign(ecdsa, Data);
        Assert.True(ManifestVerifier.Verify(Data, sig, key));
    }

    [Fact]
    public void ChangedData_ReturnsFalse()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (key, sig) = Sign(ecdsa, Data);
        var changed = (byte[])Data.Clone();
        changed[3] ^= 0x01;
        Assert.False(ManifestVerifier.Verify(changed, sig, key));
    }

    [Fact]
    public void OtherKey_ReturnsFalse()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (_, sig) = Sign(signer, Data);
        var otherKey = Convert.ToBase64String(other.ExportSubjectPublicKeyInfo());
        Assert.False(ManifestVerifier.Verify(Data, sig, otherKey));
    }

    [Fact]
    public void WrongSignatureBytes_ReturnsFalse()
    {
        // Gueltiges Base64, aber keine passende Signatur (kein Logeintrag, da keine Exception)
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var key = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
        var garbage = Convert.ToBase64String(new byte[64]);
        Assert.False(ManifestVerifier.Verify(Data, garbage, key));
    }

    [Fact]
    public void WhitespaceAroundBase64_IsTrimmed()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (key, sig) = Sign(ecdsa, Data);
        Assert.True(ManifestVerifier.Verify(Data, " " + sig + "\n", key + "\r\n"));
    }

    [Fact]
    public void ReleaseKey_IsValidP256PublicKey()
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(UpdateService.ReleaseKey.Trim()), out _);
        Assert.Equal(256, ecdsa.KeySize);
        var p = ecdsa.ExportParameters(false);
        Assert.Equal(32, p.Q.X!.Length);
        Assert.Equal(32, p.Q.Y!.Length);
    }
}
