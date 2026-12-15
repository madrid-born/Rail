using System.Buffers.Text;
using System.Formats.Asn1;
using System.Text;
using Android.Security.Keystore;
using Java.Security;
using Java.Security.Spec;

namespace Rail.Maui;

internal static class InstallationSigningKey
{
    private const string Provider = "AndroidKeyStore";
    private const string KeyName = "Rail.SignIn.Installation.v1";
    private static readonly object KeyLock = new();

    public static string ReadPublicKey()
    {
        using var store = OpenStore();
        using var certificate = store.GetCertificate(KeyName)
            ?? throw new InvalidOperationException("Rail installation certificate is unavailable.");
        return Base64Url.EncodeToString(certificate.PublicKey!.GetEncoded()!);
    }

    public static string Sign(string ticket)
    {
        if (ticket.Length is 0 or > 2048 || !ticket.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
            throw new ArgumentException("Invalid Rail sign-in ticket.", nameof(ticket));

        using var store = OpenStore();
        using var signer = Signature.GetInstance("SHA256withECDSA")!;
        var key = store.GetKey(KeyName, null) as IPrivateKey
            ?? throw new InvalidOperationException("Rail installation key is unavailable.");
        signer.InitSign(key);
        signer.Update(Encoding.UTF8.GetBytes(ticket));

        var derSignature = new AsnReader(signer.Sign()!, AsnEncodingRules.DER);
        var components = derSignature.ReadSequence();
        Span<byte> signature = stackalloc byte[64];
        signature.Clear();
        CopyComponent(components.ReadIntegerBytes().Span, signature[..32]);
        CopyComponent(components.ReadIntegerBytes().Span, signature[32..]);
        components.ThrowIfNotEmpty();
        derSignature.ThrowIfNotEmpty();
        return Base64Url.EncodeToString(signature);
    }

    private static KeyStore OpenStore()
    {
        var store = KeyStore.GetInstance(Provider)!;
        try
        {
            lock (KeyLock)
            {
                store.Load(null);
                if (!store.ContainsAlias(KeyName))
                {
                    using var generator = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmEc, Provider)!;
                    using var parameters = new KeyGenParameterSpec.Builder(KeyName, KeyStorePurpose.Sign)
                        .SetAlgorithmParameterSpec(new ECGenParameterSpec("secp256r1"))!
                        .SetDigests(KeyProperties.DigestSha256)!
                        .Build();
                    generator.Initialize(parameters);
                    generator.GenerateKeyPair()?.Dispose();
                }
            }
            return store;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    private static void CopyComponent(ReadOnlySpan<byte> integer, Span<byte> destination)
    {
        if (integer.Length == destination.Length + 1 && integer[0] == 0) integer = integer[1..];
        integer.CopyTo(destination[(destination.Length - integer.Length)..]);
    }
}
