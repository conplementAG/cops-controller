using System;
using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Signs requests for Akamai APIs with the EdgeGrid EG1-HMAC-SHA256 scheme, see
    /// https://techdocs.akamai.com/developer/docs/authenticate-with-edgegrid and Akamai's reference clients:
    ///
    ///   signingKey = base64(HMAC-SHA256(key = clientSecret, msg = timestamp))
    ///   dataToSign = method \t scheme \t host \t path?query \t canonicalizedHeaders \t contentHash \t authHeaderWithoutSignature
    ///   signature  = base64(HMAC-SHA256(key = signingKey, msg = dataToSign))
    ///
    /// No request headers are part of the signature (canonicalizedHeaders is empty) and, as in the reference clients,
    /// only POST bodies are hashed (the first maxBody bytes).
    /// </summary>
    public static class EdgeGridRequestSigner
    {
        public const string Scheme = "EG1-HMAC-SHA256";
        public const string TimestampFormat = "yyyyMMdd'T'HH:mm:ss'+0000'";
        public const int DefaultMaxBody = 131072;

        /// <summary>
        /// Adds the Authorization header to the request. Timestamp and nonce are generated unless given (tests).
        /// </summary>
        public static async Task SignAsync(HttpRequestMessage request, AkamaiCredentials credentials, DateTimeOffset? timestamp = null, string nonce = null, int maxBody = DefaultMaxBody, CancellationToken cancellationToken = default)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (credentials == null)
            {
                throw new ArgumentNullException(nameof(credentials));
            }

            if (request.RequestUri == null || !request.RequestUri.IsAbsoluteUri)
            {
                throw new ArgumentException("The request needs an absolute URI", nameof(request));
            }

            foreach (var (name, value) in new[] { ("host", credentials.Host), ("client_token", credentials.ClientToken), ("client_secret", credentials.ClientSecret), ("access_token", credentials.AccessToken) })
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ArgumentException($"The credential value {name} is empty", nameof(credentials));
                }
            }

            var timestampText = (timestamp ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
            var nonceText = string.IsNullOrEmpty(nonce) ? Guid.NewGuid().ToString() : nonce;

            var authHeaderWithoutSignature = $"{Scheme} client_token={credentials.ClientToken};access_token={credentials.AccessToken};timestamp={timestampText};nonce={nonceText};";

            var uri = request.RequestUri;
            var dataToSign = string.Join("\t",
                request.Method.Method.ToUpperInvariant(),
                uri.Scheme.ToLowerInvariant(),
                uri.Authority.ToLowerInvariant(),
                uri.PathAndQuery,
                string.Empty,
                await ContentHashAsync(request, maxBody, cancellationToken),
                authHeaderWithoutSignature);

            var signingKey = Base64Hmac(Encoding.UTF8.GetBytes(credentials.ClientSecret), timestampText);
            var signature = Base64Hmac(Encoding.UTF8.GetBytes(signingKey), dataToSign);

            request.Headers.Remove("Authorization");
            request.Headers.TryAddWithoutValidation("Authorization", authHeaderWithoutSignature + "signature=" + signature);
        }

        private static async Task<string> ContentHashAsync(HttpRequestMessage request, int maxBody, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post || request.Content == null)
            {
                return string.Empty;
            }

            var body = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            if (body.Length == 0)
            {
                return string.Empty;
            }

            var length = Math.Min(body.Length, maxBody);
            return Convert.ToBase64String(SHA256.HashData(new ReadOnlySpan<byte>(body, 0, length)));
        }

        private static string Base64Hmac(byte[] key, string message)
        {
            return Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(message)));
        }
    }
}
