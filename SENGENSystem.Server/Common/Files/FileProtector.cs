using System.Security.Cryptography;
using System.Text;

namespace SENGENSystem.Server.Common.Files
{
    /// <summary>
    /// Encrypts sensitive uploads — medical certificates — before they are stored (NFR-11), with
    /// AES-256-GCM, so a copied database or backup does not expose them.
    /// <para>
    /// The key comes from configuration (<c>Files:EncryptionKey</c>, 32 random bytes in Base64), kept
    /// out of source control like <c>Jwt:Key</c>. Back the key up with the database: a backup
    /// restored without it cannot open the encrypted files. Development and the test host use a
    /// fixed, public key when none is configured; anywhere else, with no key, sensitive uploads are
    /// refused rather than stored in the clear.
    /// </para>
    /// <para>
    /// Encrypted content starts with a short marker, so files stored before encryption was turned
    /// on (or non-sensitive files) are returned unchanged by <see cref="Unprotect"/>.
    /// </para>
    /// </summary>
    public sealed class FileProtector
    {
        private static readonly byte[] Marker = "SGENC1"u8.ToArray();
        private const int NonceSize = 12;
        private const int TagSize = 16;

        private readonly byte[]? _key;

        public FileProtector(IConfiguration configuration, IHostEnvironment environment, ILogger<FileProtector> logger)
        {
            var configured = configuration["Files:EncryptionKey"];
            if (!string.IsNullOrWhiteSpace(configured))
            {
                byte[] key;
                try
                {
                    key = Convert.FromBase64String(configured.Trim());
                }
                catch (FormatException)
                {
                    throw new InvalidOperationException("Files:EncryptionKey must be 32 random bytes encoded as Base64.");
                }
                if (key.Length != 32) throw new InvalidOperationException("Files:EncryptionKey must be 32 random bytes encoded as Base64.");
                _key = key;
            }
            else if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            {
                // Public and fixed: development data only. Never used outside Development/Testing.
                _key = SHA256.HashData(Encoding.UTF8.GetBytes("SEN-GEN development file key - not for production use"));
            }
            else
            {
                logger.LogWarning("Files:EncryptionKey is not set. Medical certificates cannot be uploaded until it is configured.");
            }
        }

        /// <summary>Whether sensitive files can be stored.</summary>
        public bool IsAvailable => _key is not null;

        public const string UnavailableMessage =
            "Medical certificates cannot be stored until file encryption is set up on the server. Please tell the school's system administrator.";

        public byte[] Protect(byte[] plain)
        {
            if (_key is null) throw new InvalidOperationException(UnavailableMessage);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var tag = new byte[TagSize];
            var cipher = new byte[plain.Length];
            using var aes = new AesGcm(_key, TagSize);
            aes.Encrypt(nonce, plain, cipher, tag);

            var output = new byte[Marker.Length + NonceSize + TagSize + cipher.Length];
            Marker.CopyTo(output, 0);
            nonce.CopyTo(output, Marker.Length);
            tag.CopyTo(output, Marker.Length + NonceSize);
            cipher.CopyTo(output, Marker.Length + NonceSize + TagSize);
            return output;
        }

        public static bool IsProtected(byte[] data) => data.Length >= Marker.Length + NonceSize + TagSize && data.AsSpan(0, Marker.Length).SequenceEqual(Marker);

        /// <summary>The original bytes; content without the marker is returned as it is.</summary>
        public byte[] Unprotect(byte[] data)
        {
            if (!IsProtected(data)) return data;
            if (_key is null) throw new InvalidOperationException("This file is encrypted and Files:EncryptionKey is not configured.");
            var nonce = data.AsSpan(Marker.Length, NonceSize);
            var tag = data.AsSpan(Marker.Length + NonceSize, TagSize);
            var cipher = data.AsSpan(Marker.Length + NonceSize + TagSize);
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return plain;
        }
    }
}
