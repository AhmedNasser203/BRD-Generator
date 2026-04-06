// Models/DocumentModels.cs - Updated Document Models
using System.Security.Cryptography;
using System.Text;

namespace DocumentAiGenerator.Services
{
    public interface IEncryptionService
    {
        string Encrypt(string password);
        string Decrypt(string encryptedPassword);
    }

    public class EncryptionService : IEncryptionService
    {
        private readonly IConfiguration _configuration;

        public EncryptionService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string Encrypt(string plainText)
        {
            var key = GetEncryptionKey();
            using (var aes = Aes.Create())
            {
                aes.Key = key;
                aes.GenerateIV();

                var encryptor = aes.CreateEncryptor(aes.Key, aes.IV);
                var passwordBytes = Encoding.UTF8.GetBytes(plainText);

                using (var msEncrypt = new MemoryStream())
                {
                    // Write IV to the beginning of the stream
                    msEncrypt.Write(aes.IV, 0, aes.IV.Length);

                    using (var csEncrypt = new CryptoStream(msEncrypt, encryptor, CryptoStreamMode.Write))
                    {
                        csEncrypt.Write(passwordBytes, 0, passwordBytes.Length);
                        csEncrypt.FlushFinalBlock();
                    }

                    return Convert.ToBase64String(msEncrypt.ToArray());
                }
            }
        }

        public string Decrypt(string cipherText)
        {
            try
            {
                var key = GetEncryptionKey();
                var encryptedBytes = Convert.FromBase64String(cipherText);

                using (var aes = Aes.Create())
                {
                    aes.Key = key;

                    // Extract IV from the beginning of the encrypted data
                    var iv = new byte[aes.IV.Length];
                    Array.Copy(encryptedBytes, 0, iv, 0, iv.Length);
                    aes.IV = iv;

                    var decryptor = aes.CreateDecryptor(aes.Key, aes.IV);
                    var cipherTextBytes = new byte[encryptedBytes.Length - iv.Length];
                    Array.Copy(encryptedBytes, iv.Length, cipherTextBytes, 0, cipherTextBytes.Length);

                    using (var msDecrypt = new MemoryStream(cipherTextBytes))
                    using (var csDecrypt = new CryptoStream(msDecrypt, decryptor, CryptoStreamMode.Read))
                    using (var srDecrypt = new StreamReader(csDecrypt))
                    {
                        return srDecrypt.ReadToEnd();
                    }
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Failed to decrypt password", ex);
            }
        }

        private byte[] GetEncryptionKey()
        {
            var keyString = _configuration["EncryptionKey"];

            if (string.IsNullOrEmpty(keyString))
            {
                throw new InvalidOperationException("EncryptionKey is not configured in appsettings.json");
            }

            if (keyString.Length < 32)
            {
                throw new InvalidOperationException("EncryptionKey must be at least 32 characters long");
            }

            // Ensure key is exactly 32 bytes (256 bits)
            return Encoding.UTF8.GetBytes(keyString.PadRight(32).Substring(0, 32));
        }
    }
}