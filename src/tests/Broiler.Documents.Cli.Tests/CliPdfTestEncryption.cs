using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Broiler.Documents.Cli.Tests;

/// <summary>
/// Minimal deterministic RC4-128 PDF fixture encryptor for CLI password tests.
/// </summary>
/// <remarks>
/// Derived from <c>Broiler.Documents.Pdf.Tests.PdfTestEncryption</c>
/// (Broiler-Platform/Broiler.Documents.Codecs commit
/// <c>cec66a46181ef54fa6c9e84c465fa9a6f3474ef3</c>) so the CLI test suite
/// remains self-contained after PDF test extraction.
/// </remarks>
internal sealed class CliPdfTestEncryption
{
    private static readonly byte[] PasswordPadding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    private const int AllPermissions = -4;

    private readonly byte[] _fileKey;

    private CliPdfTestEncryption(byte[] fileKey, byte[] fileIdentifier, string dictionary)
    {
        _fileKey = fileKey;
        FileIdentifier = fileIdentifier;
        Dictionary = dictionary;
    }

    public byte[] FileIdentifier { get; }

    public string Dictionary { get; }

    public static CliPdfTestEncryption Rc4_128(string user, string owner, int seed = 1)
    {
        var random = new Random(seed);
        byte[] fileIdentifier = new byte[16];
        random.NextBytes(fileIdentifier);

        byte[] userBytes = Encoding.Latin1.GetBytes(user);
        byte[] ownerBytes = Encoding.Latin1.GetBytes(owner);

        // Algorithm 3 (ISO 32000-1): /O from owner password.
        byte[] ownerHash = MD5.HashData(Pad(ownerBytes.Length > 0 ? ownerBytes : userBytes));
        for (int i = 0; i < 50; i++)
            ownerHash = MD5.HashData(ownerHash);

        const int length = 16;
        byte[] ownerKey = ownerHash[..length];
        byte[] o = ApplyRc4(ownerKey, Pad(userBytes));
        for (int i = 1; i <= 19; i++)
            o = ApplyRc4(ownerKey.Select(b => (byte)(b ^ i)).ToArray(), o);

        // Algorithm 2: file key.
        var input = new List<byte>(Pad(userBytes));
        input.AddRange(o);
        input.AddRange(BitConverter.GetBytes(AllPermissions));
        input.AddRange(fileIdentifier);

        byte[] key = MD5.HashData([.. input]);
        for (int i = 0; i < 50; i++)
            key = MD5.HashData(key[..length]);

        byte[] fileKey = key[..length];

        // Algorithm 5: /U for revision 3.
        byte[] u = ApplyRc4(fileKey, MD5.HashData([.. PasswordPadding, .. fileIdentifier]));
        for (int i = 1; i <= 19; i++)
            u = ApplyRc4(fileKey.Select(b => (byte)(b ^ i)).ToArray(), u);

        byte[] salt = new byte[16];
        random.NextBytes(salt);
        u = [.. u, .. salt];

        string dictionary = string.Create(CultureInfo.InvariantCulture,
            $"<< /Filter /Standard /V 2 /R 3 /Length 128 /P {AllPermissions} /O <{Hex(o)}> /U <{Hex(u)}> >>");

        return new CliPdfTestEncryption(fileKey, fileIdentifier, dictionary);
    }

    public byte[] EncryptStream(byte[] plain, int objectNumber, int generation)
    {
        var input = new List<byte>(_fileKey)
        {
            (byte)objectNumber,
            (byte)(objectNumber >> 8),
            (byte)(objectNumber >> 16),
            (byte)generation,
            (byte)(generation >> 8),
        };
        byte[] objectKey = MD5.HashData([.. input])[..Math.Min(_fileKey.Length + 5, 16)];
        return ApplyRc4(objectKey, plain);
    }

    internal static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    private static byte[] Pad(byte[] password)
    {
        byte[] padded = new byte[32];
        int length = Math.Min(password.Length, 32);
        Array.Copy(password, padded, length);
        Array.Copy(PasswordPadding, 0, padded, length, 32 - length);
        return padded;
    }

    private static byte[] ApplyRc4(byte[] key, byte[] data)
    {
        byte[] s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) % 256;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] output = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) % 256;
            j = (j + s[i]) % 256;
            (s[i], s[j]) = (s[j], s[i]);
            output[n] = (byte)(data[n] ^ s[(s[i] + s[j]) % 256]);
        }

        return output;
    }
}
