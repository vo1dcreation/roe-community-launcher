using System.Security.Cryptography;

namespace ROECommunityLauncher.Services;

public static class ManifestVerifier
{
    /// <summary>Prueft eine ECDSA-P-256/SHA-256-Signatur (IEEE-P1363, Base64) ueber die rohen Manifest-Bytes.</summary>
    public static bool Verify(byte[] manifestBytes, string signatureBase64, string publicKeySpkiBase64)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeySpkiBase64.Trim()), out _);
            return ecdsa.VerifyData(manifestBytes, Convert.FromBase64String(signatureBase64.Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception ex)
        {
            Log.Write("Signaturpruefung: " + ex.Message);
            return false;
        }
    }
}
