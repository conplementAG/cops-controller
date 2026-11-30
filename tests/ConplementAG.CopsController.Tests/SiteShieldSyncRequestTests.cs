using System;
using System.Linq;
using ConplementAG.CopsController.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class SiteShieldSyncRequestTests
    {
        private const string ParentJson = @"{
            ""apiVersion"": ""coreops.conplement.cloud/v1"",
            ""kind"": ""CopsTraefikSiteShieldMiddleware"",
            ""metadata"": { ""name"": ""siteshield"", ""namespace"": ""myapp"", ""generation"": 2, ""uid"": ""0a1b"" },
            ""spec"": {
                ""mapId"": 12345,
                ""additionalSourceRanges"": [ ""10.0.0.0/8"" ],
                ""ipStrategy"": { ""depth"": 1, ""excludedIPs"": [ ""10.0.0.1"" ] }
            },
            ""status"": { ""state"": ""Ready"", ""lastCidrChange"": ""2026-01-01T00:00:00Z"", ""cidrCount"": 2, ""mapAlias"": ""prod-map"", ""acknowledged"": true }
        }";

        private const string ChildJson = @"{
            ""apiVersion"": ""traefik.io/v1alpha1"",
            ""kind"": ""Middleware"",
            ""metadata"": {
                ""name"": ""siteshield"", ""namespace"": ""myapp"", ""uid"": ""ffff"", ""resourceVersion"": ""17"",
                ""labels"": { ""controller-uid"": ""0a1b"" },
                ""ownerReferences"": [ { ""kind"": ""CopsTraefikSiteShieldMiddleware"", ""name"": ""siteshield"" } ]
            },
            ""spec"": { ""ipAllowList"": { ""sourceRange"": [ ""1.2.3.4/32"", ""5.6.7.8/32"" ], ""ipStrategy"": { ""depth"": 1 } } }
        }";

        private static JObject Request(string childKey = "siteshield", bool withChildrenMap = true)
        {
            var request = new JObject
            {
                ["controller"] = new JObject { ["kind"] = "CompositeController" },
                ["parent"] = JObject.Parse(ParentJson),
                ["related"] = new JObject(),
                ["finalizing"] = false
            };

            if (withChildrenMap)
            {
                var middlewares = new JObject();
                if (childKey != null)
                {
                    middlewares[childKey] = JObject.Parse(ChildJson);
                }

                request["children"] = new JObject { ["Middleware.traefik.io/v1alpha1"] = middlewares };
            }

            return request;
        }

        [Fact]
        public void Parse_ReadsParent()
        {
            var parsed = SiteShieldSyncRequest.Parse(Request());

            var parent = parsed.Parent;
            Assert.Equal("CopsTraefikSiteShieldMiddleware", parent.Kind);
            Assert.Equal("siteshield", parent.Metadata.Name);
            Assert.Equal("myapp", parent.Metadata.Namespace);
            Assert.Equal(2, parent.Metadata.Generation);
            Assert.Equal(12345, parent.Spec.MapId);
            Assert.Equal(new[] { "10.0.0.0/8" }, parent.Spec.AdditionalSourceRanges);
            Assert.Equal(1, parent.Spec.IpStrategy.Depth);
            Assert.Equal(new[] { "10.0.0.1" }, parent.Spec.IpStrategy.ExcludedIPs);
            Assert.Null(parent.Spec.IpStrategy.Ipv6Subnet);
            Assert.Equal("Ready", parent.Status.State);
            Assert.Equal("2026-01-01T00:00:00Z", parent.Status.LastCidrChange);
            Assert.Equal(2, parent.Status.CidrCount);
            Assert.Equal("prod-map", parent.Status.MapAlias);
            Assert.True(parent.Status.Acknowledged);
        }

        [Fact]
        public void Parse_ReadsObservedChildWithoutServerSideMetadata()
        {
            var parsed = SiteShieldSyncRequest.Parse(Request());

            var child = parsed.ObservedChild;
            Assert.NotNull(child);
            Assert.Equal("traefik.io/v1alpha1", child.ApiVersion);
            Assert.Equal("Middleware", child.Kind);
            Assert.Equal("siteshield", child.Metadata.Name);
            Assert.Equal("myapp", child.Metadata.Namespace);
            Assert.Equal(new[] { "1.2.3.4/32", "5.6.7.8/32" }, child.Spec.IpAllowList.SourceRange);
            Assert.Equal(1, child.Spec.IpAllowList.IpStrategy.Depth);

            // re-emitting the observed child must not carry uid, resourceVersion, labels or owner references
            var reEmitted = JObject.FromObject(child);
            Assert.Equal(new[] { "name", "namespace" }, ((JObject)reEmitted["metadata"]).Properties().Select(p => p.Name).ToArray());
        }

        [Fact]
        public void Parse_SupportsHookVersion2ChildKey()
        {
            var parsed = SiteShieldSyncRequest.Parse(Request(childKey: "myapp/siteshield"));

            Assert.NotNull(parsed.ObservedChild);
        }

        [Fact]
        public void Parse_WithoutObservedChild_ReturnsNull()
        {
            Assert.Null(SiteShieldSyncRequest.Parse(Request(childKey: null)).ObservedChild);
            Assert.Null(SiteShieldSyncRequest.Parse(Request(withChildrenMap: false)).ObservedChild);
        }

        [Fact]
        public void Parse_RejectsMissingBody()
        {
            Assert.Throws<ArgumentException>(() => SiteShieldSyncRequest.Parse(null));
            Assert.Throws<ArgumentException>(() => SiteShieldSyncRequest.Parse(new JObject()));
        }

        [Fact]
        public void Parse_RejectsOtherKinds()
        {
            var request = Request();
            request["parent"]["kind"] = "CopsNamespace";

            var ex = Assert.Throws<ArgumentException>(() => SiteShieldSyncRequest.Parse(request));
            Assert.Contains("CopsNamespace", ex.Message);
        }

        [Fact]
        public void Parse_RejectsParentWithoutNamespaceOrSpec()
        {
            var withoutNamespace = Request();
            ((JObject)withoutNamespace["parent"]["metadata"]).Remove("namespace");
            Assert.Throws<ArgumentException>(() => SiteShieldSyncRequest.Parse(withoutNamespace));

            var withoutSpec = Request();
            ((JObject)withoutSpec["parent"]).Remove("spec");
            Assert.Throws<ArgumentException>(() => SiteShieldSyncRequest.Parse(withoutSpec));
        }
    }
}
