using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;
using Newtonsoft.Json;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Minimal Akamai Site Shield API client. Requests are signed with EdgeGrid (EG1-HMAC-SHA256, see
    /// <see cref="EdgeGridRequestSigner"/>) using the credentials of the resource being synced, so no credentials
    /// are bound to the HttpClient itself.
    /// </summary>
    public class AkamaiSiteShieldClient : IAkamaiSiteShieldClient
    {
        public const string HttpClientName = "akamai-siteshield";

        private const string UnexpectedBodyMessage = "Akamai SiteShield API returned an unexpected response body";

        private readonly IHttpClientFactory _httpClientFactory;

        public AkamaiSiteShieldClient(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        }

        public async Task<AkamaiSiteShieldMap> GetMapAsync(AkamaiCredentials credentials, long mapId, CancellationToken cancellationToken)
        {
            if (credentials == null)
            {
                throw new ArgumentNullException(nameof(credentials));
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{credentials.Host}/siteshield/v1/maps/{mapId}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            try
            {
                // sign last: the signature covers the final request
                await EdgeGridRequestSigner.SignAsync(request, credentials, cancellationToken: cancellationToken);
            }
            catch (ArgumentException ex)
            {
                // the message names the offending credential key, never its value
                throw new AkamaiCredentialsException($"Akamai credentials are invalid: {ex.Message}", ex);
            }

            using var response = await _httpClientFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // the Akamai error body (type, title, detail) explains the failure, it is logged but never put into the status
                var errorBody = await ReadBodyForLogAsync(response, cancellationToken);
                throw new AkamaiSiteShieldApiException(ErrorMessage(response.StatusCode, mapId), response.StatusCode, responseBody: errorBody);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            AkamaiSiteShieldMap map;

            try
            {
                map = JsonConvert.DeserializeObject<AkamaiSiteShieldMap>(json);
            }
            catch (JsonException ex)
            {
                throw new AkamaiSiteShieldApiException(UnexpectedBodyMessage, response.StatusCode, ex);
            }

            if (map?.Id == null)
            {
                throw new AkamaiSiteShieldApiException(UnexpectedBodyMessage, response.StatusCode);
            }

            return map;
        }

        private static string ErrorMessage(HttpStatusCode statusCode, long mapId)
        {
            switch (statusCode)
            {
                case HttpStatusCode.NotFound:
                    return $"Akamai SiteShield map {mapId} not found (HTTP 404)";
                case HttpStatusCode.Forbidden:
                    return $"Access to Akamai SiteShield map {mapId} denied (HTTP 403); check the permissions of the API client";
                case HttpStatusCode.Unauthorized:
                    return "Akamai SiteShield authentication failed (HTTP 401); check the credentials secret";
                default:
                    return $"Akamai SiteShield API returned HTTP {(int)statusCode}";
            }
        }

        private static async Task<string> ReadBodyForLogAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            const int maxLength = 2000;

            try
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                return body.Length > maxLength ? body.Substring(0, maxLength) + "..." : body;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return null;
            }
        }

    }
}
