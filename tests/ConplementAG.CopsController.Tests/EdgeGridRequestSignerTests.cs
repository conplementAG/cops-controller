using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class EdgeGridRequestSignerTests
    {
        private const string Host = "akab-h05tnam3wl42son7nktnlnnx-kbob3i3v.luna.akamaiapis.net";
        private const string ClientToken = "akab-c113ntt0k3n4qtari252bfxxbsl-yvsdj";
        private const string ClientSecret = "C113nt53KR3TN6N90yVuAgICxIRwsObLi0E67/N8eRN=";
        private const string AccessToken = "akab-acc35t0k3nodujqunph3w7hzp7-gtm6ij";

        private static readonly AkamaiCredentials Credentials = new AkamaiCredentials(Host, ClientToken, ClientSecret, AccessToken);

        private static readonly Regex AuthorizationPattern = new Regex(
            @"^EG1-HMAC-SHA256 client_token=(?<ct>[^;]+);access_token=(?<at>[^;]+);timestamp=(?<ts>[^;]+);nonce=(?<nonce>[^;]+);signature=(?<sig>[^;]+)$");

        /// <summary>
        /// Independent re-implementation of the algorithm as documented by Akamai and implemented by the reference
        /// clients (edgegrid-python / edgegrid-golang). Kept separate from the production code on purpose.
        /// </summary>
        private static string ReferenceSignature(string method, string host, string relativeUrl, string contentHash, string timestamp, string nonce)
        {
            var authHeaderWithoutSignature = $"EG1-HMAC-SHA256 client_token={ClientToken};access_token={AccessToken};timestamp={timestamp};nonce={nonce};";
            var dataToSign = string.Join("\t", method, "https", host, relativeUrl, "", contentHash, authHeaderWithoutSignature);

            var signingKey = Base64Hmac(Encoding.UTF8.GetBytes(ClientSecret), timestamp);
            return Base64Hmac(Encoding.UTF8.GetBytes(signingKey), dataToSign);
        }

        private static string Base64Hmac(byte[] key, string message)
        {
            using var hmac = new HMACSHA256(key);
            return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
        }

        private static Match Authorization(HttpRequestMessage request)
        {
            var authorization = string.Join(" ", request.Headers.GetValues("Authorization"));
            var match = AuthorizationPattern.Match(authorization);
            Assert.True(match.Success, "unexpected Authorization header format: " + authorization);
            return match;
        }

        [Theory]
        [InlineData("/siteshield/v1/maps/3974")]
        [InlineData("/siteshield/v1/maps/3974?accountSwitchKey=1-ABC%3A1-DEF")]
        public async Task SignAsync_Get_MatchesReferenceAlgorithmWithCurrentTimestamp(string relativeUrl)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}{relativeUrl}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            await EdgeGridRequestSigner.SignAsync(request, Credentials);

            var match = Authorization(request);
            Assert.Equal(ClientToken, match.Groups["ct"].Value);
            Assert.Equal(AccessToken, match.Groups["at"].Value);

            var timestamp = match.Groups["ts"].Value;
            Assert.Matches(@"^\d{8}T\d{2}:\d{2}:\d{2}\+0000$", timestamp);
            var parsedTimestamp = DateTimeOffset.ParseExact(timestamp, "yyyyMMdd'T'HH:mm:ss'+0000'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            Assert.True(Math.Abs((DateTimeOffset.UtcNow - parsedTimestamp).TotalSeconds) < 30, "timestamp is not the current UTC time: " + timestamp);

            var nonce = match.Groups["nonce"].Value;
            Assert.True(Guid.TryParse(nonce, out _), "nonce is not a guid: " + nonce);

            Assert.Equal(ReferenceSignature("GET", Host, relativeUrl, "", timestamp, nonce), match.Groups["sig"].Value);
        }

        [Fact]
        public async Task SignAsync_UsesGivenTimestampAndNonce()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}/siteshield/v1/maps/3974");

            await EdgeGridRequestSigner.SignAsync(request, Credentials, new DateTimeOffset(2026, 11, 30, 12, 34, 56, TimeSpan.FromHours(2)), "nonce-xx-xxxx-xxxx-xxxx-xxxxxxxxxxxx");

            var match = Authorization(request);
            Assert.Equal("20261130T10:34:56+0000", match.Groups["ts"].Value);
            Assert.Equal("nonce-xx-xxxx-xxxx-xxxx-xxxxxxxxxxxx", match.Groups["nonce"].Value);
            Assert.Equal(ReferenceSignature("GET", Host, "/siteshield/v1/maps/3974", "", "20261130T10:34:56+0000", "nonce-xx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"), match.Groups["sig"].Value);
        }

        [Fact]
        public async Task SignAsync_Post_HashesTheBodyUpToMaxBody()
        {
            const string body = "{\"key\":\"value\",\"padding\":\"0123456789\"}";
            var request = new HttpRequestMessage(HttpMethod.Post, $"https://{Host}/siteshield/v1/maps/3974/acknowledge") { Content = new StringContent(body, Encoding.UTF8, "application/json") };

            await EdgeGridRequestSigner.SignAsync(request, Credentials, new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero), "n", maxBody: 16);

            var expectedHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body.Substring(0, 16))));
            Assert.Equal(ReferenceSignature("POST", Host, "/siteshield/v1/maps/3974/acknowledge", expectedHash, "20261130T10:00:00+0000", "n"), Authorization(request).Groups["sig"].Value);
        }

        [Fact]
        public async Task SignAsync_ReplacesAnExistingAuthorizationHeader()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}/siteshield/v1/maps/3974");
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer stale");

            await EdgeGridRequestSigner.SignAsync(request, Credentials);

            Assert.Single(request.Headers.GetValues("Authorization"));
            Authorization(request);
        }

        [Fact]
        public async Task SignAsync_RejectsEmptyCredentialValues()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}/siteshield/v1/maps/3974");

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => EdgeGridRequestSigner.SignAsync(request, new AkamaiCredentials(Host, "", ClientSecret, AccessToken)));

            Assert.Contains("client_token", ex.Message);
            Assert.DoesNotContain(ClientSecret, ex.Message);
        }

        [Fact]
        public async Task SignAsync_RejectsRelativeUris()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/siteshield/v1/maps/3974", UriKind.Relative));

            await Assert.ThrowsAsync<ArgumentException>(() => EdgeGridRequestSigner.SignAsync(request, Credentials));
        }
    }
}
