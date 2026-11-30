using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class AkamaiSiteShieldClientTests
    {
        private const string MapJson = @"{
            ""id"": 12345, ""mapAlias"": ""prod-map"", ""ruleName"": ""s12345.akamaiedge.net"", ""service"": ""S"", ""type"": ""Production"",
            ""currentCidrs"": [ ""23.0.0.0/12"", ""2.16.0.0/13"" ], ""proposedCidrs"": [ ""104.64.0.0/10"" ],
            ""acknowledged"": false, ""acknowledgeRequiredBy"": 1767225600000, ""latestTicketId"": 42,
            ""contacts"": [ ""someone@example.com"" ], ""shared"": false
        }";

        /// <summary>Captures the outgoing request (the client disposes it after sending) and answers with a canned response.</summary>
        private sealed class FakeHttpMessageHandler : HttpMessageHandler
        {
            private readonly HttpStatusCode _statusCode;
            private readonly string _body;

            public FakeHttpMessageHandler(HttpStatusCode statusCode, string body)
            {
                _statusCode = statusCode;
                _body = body;
            }

            public HttpMethod Method { get; private set; }
            public Uri Uri { get; private set; }
            public Dictionary<string, string> Headers { get; } = new Dictionary<string, string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Method = request.Method;
                Uri = request.RequestUri;
                foreach (var header in request.Headers)
                {
                    Headers[header.Key] = string.Join(", ", header.Value);
                }

                return Task.FromResult(new HttpResponseMessage(_statusCode) { Content = new StringContent(_body ?? "") });
            }
        }

        private sealed class FakeHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;

            public FakeHttpClientFactory(HttpMessageHandler handler)
            {
                _handler = handler;
            }

            public List<string> RequestedNames { get; } = new List<string>();

            public HttpClient CreateClient(string name)
            {
                RequestedNames.Add(name);
                return new HttpClient(_handler, disposeHandler: false);
            }
        }

        private static readonly AkamaiCredentials Credentials = new AkamaiCredentials("akab-x.luna.akamaiapis.net", "akab-client-token", "c2VjcmV0", "akab-access-token");

        private static (AkamaiSiteShieldClient client, FakeHttpMessageHandler handler, FakeHttpClientFactory factory) Setup(HttpStatusCode statusCode, string body)
        {
            var handler = new FakeHttpMessageHandler(statusCode, body);
            var factory = new FakeHttpClientFactory(handler);
            return (new AkamaiSiteShieldClient(factory), handler, factory);
        }

        [Fact]
        public async Task GetMapAsync_SendsSignedGetRequestToSiteShieldApi()
        {
            var (client, handler, factory) = Setup(HttpStatusCode.OK, MapJson);

            await client.GetMapAsync(Credentials, 12345, CancellationToken.None);

            Assert.Equal(new[] { AkamaiSiteShieldClient.HttpClientName }, factory.RequestedNames);
            Assert.Equal(HttpMethod.Get, handler.Method);
            Assert.Equal("https://akab-x.luna.akamaiapis.net/siteshield/v1/maps/12345", handler.Uri.ToString());
            Assert.Equal("application/json", handler.Headers["Accept"]);

            var authorization = handler.Headers["Authorization"];
            Assert.StartsWith("EG1-HMAC-SHA256 ", authorization);
            Assert.Contains("client_token=akab-client-token;", authorization);
            Assert.Contains("access_token=akab-access-token;", authorization);
            Assert.Contains("timestamp=", authorization);
            Assert.Contains("nonce=", authorization);
            Assert.Contains("signature=", authorization);
            Assert.DoesNotContain("c2VjcmV0", authorization);
        }

        [Fact]
        public async Task GetMapAsync_MapsResponseAndIgnoresUnknownFields()
        {
            var (client, _, _) = Setup(HttpStatusCode.OK, MapJson);

            var map = await client.GetMapAsync(Credentials, 12345, CancellationToken.None);

            Assert.Equal(12345, map.Id);
            Assert.Equal("prod-map", map.MapAlias);
            Assert.Equal("s12345.akamaiedge.net", map.RuleName);
            Assert.Equal(new[] { "23.0.0.0/12", "2.16.0.0/13" }, map.CurrentCidrs);
            Assert.Equal(new[] { "104.64.0.0/10" }, map.ProposedCidrs);
            Assert.False(map.Acknowledged);
            Assert.Equal(1767225600000, map.AcknowledgeRequiredBy);
            Assert.Equal(42, map.LatestTicketId);
        }

        [Theory]
        [InlineData(HttpStatusCode.NotFound, "Akamai SiteShield map 12345 not found (HTTP 404)")]
        [InlineData(HttpStatusCode.Forbidden, "Access to Akamai SiteShield map 12345 denied (HTTP 403); check the permissions of the API client")]
        [InlineData(HttpStatusCode.Unauthorized, "Akamai SiteShield authentication failed (HTTP 401); check the credentials secret")]
        [InlineData(HttpStatusCode.InternalServerError, "Akamai SiteShield API returned HTTP 500")]
        [InlineData(HttpStatusCode.TooManyRequests, "Akamai SiteShield API returned HTTP 429")]
        public async Task GetMapAsync_ErrorStatus_ReportsStableMessage(HttpStatusCode statusCode, string expectedMessage)
        {
            var (client, _, _) = Setup(statusCode, @"{ ""type"": ""error"", ""detail"": ""some volatile detail with request id 0xdeadbeef"" }");

            var ex = await Assert.ThrowsAsync<AkamaiSiteShieldApiException>(() => client.GetMapAsync(Credentials, 12345, CancellationToken.None));

            Assert.Equal(expectedMessage, ex.Message);
            Assert.Equal(statusCode, ex.StatusCode);
            Assert.Contains("0xdeadbeef", ex.ResponseBody);
        }

        [Theory]
        [InlineData("this is not json")]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("")]
        public async Task GetMapAsync_UnexpectedBody_ReportsStableMessage(string body)
        {
            var (client, _, _) = Setup(HttpStatusCode.OK, body);

            var ex = await Assert.ThrowsAsync<AkamaiSiteShieldApiException>(() => client.GetMapAsync(Credentials, 12345, CancellationToken.None));

            Assert.Equal("Akamai SiteShield API returned an unexpected response body", ex.Message);
        }

        [Fact]
        public async Task GetMapAsync_RequiresCredentials()
        {
            var (client, _, _) = Setup(HttpStatusCode.OK, MapJson);

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.GetMapAsync(null, 12345, CancellationToken.None));
        }
    }
}
