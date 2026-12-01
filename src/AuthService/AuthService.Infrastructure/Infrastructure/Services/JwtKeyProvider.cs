using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace AuthService.Infrastructure.Services
{
    // Loads the RSA private key once (RS256). Only AuthService holds it, so only
    // AuthService can issue tokens; every other service validates them with the
    // public key (Jwt:PublicKey) and could not forge one even if compromised.
    //
    // Jwt:PrivateKey = base64 of the PKCS#8 DER private key (see README to generate it).
    public sealed class JwtKeyProvider : IDisposable
    {
        public const string KeyId = "medic-auth-rs256";

        private readonly RSA _rsa;

        public JwtKeyProvider(IConfiguration configuration)
        {
            var privateKey = configuration["Jwt:PrivateKey"];
            if (string.IsNullOrWhiteSpace(privateKey))
                throw new InvalidOperationException(
                    "Missing configuration: Jwt:PrivateKey (base64 PKCS#8 RSA private key, see README)");

            _rsa = RSA.Create();
            _rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _);

            SigningCredentials = new SigningCredentials(
                new RsaSecurityKey(_rsa) { KeyId = KeyId },
                SecurityAlgorithms.RsaSha256);

            // Public half only — what AuthService itself uses to validate tokens
            ValidationKey = new RsaSecurityKey(_rsa.ExportParameters(includePrivateParameters: false)) { KeyId = KeyId };
        }

        public SigningCredentials SigningCredentials { get; }

        public SecurityKey ValidationKey { get; }

        public void Dispose() => _rsa.Dispose();
    }
}
