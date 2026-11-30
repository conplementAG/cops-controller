using System;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Controllers;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class SiteShieldSyncControllerTests
    {
        private sealed class FakeCredentialsProvider : IAkamaiCredentialsProvider
        {
            public Func<string, AkamaiCredentials> Result { get; set; } = _ => new AkamaiCredentials("akab-x.luna.akamaiapis.net", "ct", "cs", "at");

            public Task<AkamaiCredentials> GetCredentialsAsync(string @namespace, CancellationToken cancellationToken) => Task.FromResult(Result(@namespace));
        }

        private sealed class FakeSiteShieldClient : IAkamaiSiteShieldClient
        {
            public Func<long, AkamaiSiteShieldMap> Result { get; set; } = _ => TestData.Map();

            public Task<AkamaiSiteShieldMap> GetMapAsync(AkamaiCredentials credentials, long mapId, CancellationToken cancellationToken) => Task.FromResult(Result(mapId));
        }

        private static JObject Request(bool withObservedChild)
        {
            var request = new JObject
            {
                ["parent"] = JObject.FromObject(TestData.Parent()),
                ["children"] = new JObject { ["Middleware.traefik.io/v1alpha1"] = new JObject() }
            };

            if (withObservedChild)
            {
                request["children"]["Middleware.traefik.io/v1alpha1"]["siteshield"] = JObject.FromObject(TestData.ObservedChild());
            }

            return request;
        }

        private static SiteShieldSyncController Controller(FakeCredentialsProvider credentialsProvider = null, FakeSiteShieldClient siteShieldClient = null)
        {
            return new SiteShieldSyncController(credentialsProvider ?? new FakeCredentialsProvider(), siteShieldClient ?? new FakeSiteShieldClient(), TestData.Builder());
        }

        private static JObject Body(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<JObject>(ok.Value);
        }

        [Fact]
        public async Task Sync_Success_ReturnsMiddlewareAndReadyStatus()
        {
            var result = await Controller().Sync(Request(withObservedChild: false), CancellationToken.None);

            var body = Body(result);
            Assert.Equal("Ready", (string)body["status"]["state"]);
            Assert.Equal("siteshield", (string)body["children"][0]["metadata"]["name"]);
            Assert.Equal("myapp", (string)body["children"][0]["metadata"]["namespace"]);
            Assert.Equal(TestData.DefaultSourceRange, body["children"][0]["spec"]["ipAllowList"]["sourceRange"].ToObject<string[]>());
        }

        [Fact]
        public async Task Sync_SiteShieldFailure_ReportsErrorStatusAndKeepsObservedChild()
        {
            var client = new FakeSiteShieldClient { Result = mapId => throw new AkamaiSiteShieldApiException($"Akamai SiteShield map {mapId} not found (HTTP 404)") };

            var result = await Controller(siteShieldClient: client).Sync(Request(withObservedChild: true), CancellationToken.None);

            var body = Body(result);
            Assert.Equal("Error", (string)body["status"]["state"]);
            Assert.Equal("Akamai SiteShield map 12345 not found (HTTP 404)", (string)body["status"]["message"]);
            Assert.Equal(300, (int)body["resyncAfterSeconds"]);
            Assert.Equal(new[] { "1.2.3.4/32", "5.6.7.8/32" }, body["children"][0]["spec"]["ipAllowList"]["sourceRange"].ToObject<string[]>());
        }

        [Fact]
        public async Task Sync_CredentialsFailure_ReportsErrorStatus()
        {
            var provider = new FakeCredentialsProvider { Result = ns => throw new AkamaiCredentialsException($"Credentials secret {ns}/akamai-siteshield-credentials not found") };

            var result = await Controller(credentialsProvider: provider).Sync(Request(withObservedChild: false), CancellationToken.None);

            var body = Body(result);
            Assert.Equal("Error", (string)body["status"]["state"]);
            Assert.Equal("Credentials secret myapp/akamai-siteshield-credentials not found", (string)body["status"]["message"]);
            Assert.Empty((JArray)body["children"]);
        }

        [Fact]
        public async Task Sync_UnexpectedFailure_ReportsOnlyTheExceptionType()
        {
            var client = new FakeSiteShieldClient { Result = _ => throw new InvalidOperationException("volatile details 0xdeadbeef") };

            var result = await Controller(siteShieldClient: client).Sync(Request(withObservedChild: true), CancellationToken.None);

            var body = Body(result);
            Assert.Equal("Error", (string)body["status"]["state"]);
            Assert.Equal("Akamai SiteShield sync failed: InvalidOperationException", (string)body["status"]["message"]);
            Assert.Single((JArray)body["children"]);
        }

        [Fact]
        public async Task Sync_MalformedRequest_ReturnsInternalServerError()
        {
            var emptyBody = await Controller().Sync(new JObject(), CancellationToken.None);
            Assert.Equal(500, Assert.IsType<StatusCodeResult>(emptyBody).StatusCode);

            var noBody = await Controller().Sync(null, CancellationToken.None);
            Assert.Equal(500, Assert.IsType<StatusCodeResult>(noBody).StatusCode);

            var nullParent = await Controller().Sync(new JObject { ["parent"] = JValue.CreateNull() }, CancellationToken.None);
            Assert.Equal(500, Assert.IsType<StatusCodeResult>(nullParent).StatusCode);

            var scalarParent = await Controller().Sync(new JObject { ["parent"] = "not an object" }, CancellationToken.None);
            Assert.Equal(500, Assert.IsType<StatusCodeResult>(scalarParent).StatusCode);

            var otherKind = Request(withObservedChild: false);
            otherKind["parent"]["kind"] = "CopsNamespace";
            var wrongKind = await Controller().Sync(otherKind, CancellationToken.None);
            Assert.Equal(500, Assert.IsType<StatusCodeResult>(wrongKind).StatusCode);
        }

        [Fact]
        public void Get_ReportsAlive()
        {
            Assert.Equal("I am alive.", Controller().Get().Value);
        }
    }
}
