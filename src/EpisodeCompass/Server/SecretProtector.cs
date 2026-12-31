using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Encrypts a stored secret with a random key kept in a separate file. This protects a copied settings file; it
    /// cannot protect against someone who can read both files, because scans must decrypt unattended.
    /// </summary>
    internal sealed class SecretProtector
    {
        private const string Prefix = "enc1:";
        private const int KeyLength = 64, IvLength = 16, MacLength = 32;

        private readonly string keyPath;

        public SecretProtector(string keyPath) { this.keyPath = keyPath; }

        public static bool IsProtected(string value) => value.StartsWith(Prefix, StringComparison.Ordinal);

        public string Protect(string secret)
        {
            var key = ReadKey() ?? CreateKey();
            using (var aes = Aes.Create())
            {
                aes.Key = key.Take(32).ToArray();
                var plain = Encoding.UTF8.GetBytes(secret);
                byte[] body;
                using (var encryptor = aes.CreateEncryptor())
                    body = aes.IV.Concat(encryptor.TransformFinalBlock(plain, 0, plain.Length)).ToArray();
                return Prefix + Convert.ToBase64String(body.Concat(Mac(key, body)).ToArray());
            }
        }

        /// <summary>Returns null when the key file is missing or does not match the value.</summary>
        public string Unprotect(string value)
        {
            var key = ReadKey();
            if (key == null) return null;
            byte[] data;
            try { data = Convert.FromBase64String(value.Substring(Prefix.Length)); }
            catch (FormatException) { return null; }
            if (data.Length <= IvLength + MacLength) return null;

            var body = data.Take(data.Length - MacLength).ToArray();
            var expected = Mac(key, body);
            var difference = 0;
            for (var i = 0; i < MacLength; i++) difference |= expected[i] ^ data[body.Length + i];
            if (difference != 0) return null;

            using (var aes = Aes.Create())
            {
                aes.Key = key.Take(32).ToArray();
                aes.IV = body.Take(IvLength).ToArray();
                using (var decryptor = aes.CreateDecryptor())
                    return Encoding.UTF8.GetString(decryptor.TransformFinalBlock(body, IvLength, body.Length - IvLength));
            }
        }

        private static byte[] Mac(byte[] key, byte[] body)
        {
            using (var hmac = new HMACSHA256(key.Skip(32).ToArray())) return hmac.ComputeHash(body);
        }

        private byte[] ReadKey()
        {
            if (!File.Exists(keyPath)) return null;
            var key = File.ReadAllBytes(keyPath);
            return key.Length == KeyLength ? key : null;
        }

        private byte[] CreateKey()
        {
            var key = new byte[KeyLength];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(key);
            Directory.CreateDirectory(Path.GetDirectoryName(keyPath));
            File.WriteAllBytes(keyPath, key);
            return key;
        }
    }
}
