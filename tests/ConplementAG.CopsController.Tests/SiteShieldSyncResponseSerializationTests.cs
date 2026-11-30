using ConplementAG.CopsController.Models;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class SiteShieldSyncResponseSerializationTests
    {
        [Fact]
        public void ToJObject_SuccessResponse_HasMetacontrollerShapeWithoutNulls()
        {
            var parent = TestData.Parent(ipStrategy: new TraefikIpStrategy { Depth = 1 });
            var json = TestData.Builder().BuildSuccess(parent, null, TestData.Map()).ToJObject();

            Assert.Null(json["resyncAfterSeconds"]);

            var status = (JObject)json["status"];
            Assert.Equal("Ready", (string)status["state"]);
            Assert.Equal(TestData.NowAsStatusTimestamp, (string)status["lastCidrChange"]);
            Assert.Equal(JTokenType.String, status["lastCidrChange"].Type);
            Assert.Equal(12345, (long)status["mapId"]);
            Assert.Equal(3, (long)status["observedGeneration"]);

            var child = (JObject)Assert.Single((JArray)json["children"]);
            Assert.Equal("traefik.io/v1alpha1", (string)child["apiVersion"]);
            Assert.Equal("Middleware", (string)child["kind"]);
            Assert.Equal("siteshield", (string)child["metadata"]["name"]);
            Assert.Equal("myapp", (string)child["metadata"]["namespace"]);
            Assert.Equal(TestData.DefaultSourceRange, child["spec"]["ipAllowList"]["sourceRange"].ToObject<string[]>());
            Assert.Equal(1, (int)child["spec"]["ipAllowList"]["ipStrategy"]["depth"]);
            Assert.Null(child["spec"]["ipAllowList"]["ipStrategy"]["excludedIPs"]);
            Assert.Null(child["spec"]["ipAllowList"]["ipStrategy"]["ipv6Subnet"]);
        }

        [Fact]
        public void ToJObject_WithoutIpStrategy_OmitsIt()
        {
            var json = TestData.Builder().BuildSuccess(TestData.Parent(), null, TestData.Map()).ToJObject();

            Assert.Null(json["children"][0]["spec"]["ipAllowList"]["ipStrategy"]);
        }

        [Fact]
        public void ToJObject_ErrorResponse_OmitsNullStatusMembersAndKeepsEmptyChildrenArray()
        {
            var json = TestData.Builder().BuildError(TestData.Parent(), null, "something failed", retry: false).ToJObject();

            var status = (JObject)json["status"];
            Assert.Equal("Error", (string)status["state"]);
            Assert.Equal("something failed", (string)status["message"]);
            Assert.Null(status["mapAlias"]);
            Assert.Null(status["cidrCount"]);
            Assert.Null(status["acknowledged"]);
            Assert.Null(status["lastCidrChange"]);
            Assert.Null(json["resyncAfterSeconds"]);

            Assert.Equal(JTokenType.Array, json["children"].Type);
            Assert.Empty((JArray)json["children"]);
        }

        [Fact]
        public void ToJObject_ErrorResponseWithRetry_ContainsResyncAfterSeconds()
        {
            var json = TestData.Builder(errorResyncAfterSeconds: 300).BuildError(TestData.Parent(), TestData.ObservedChild(), "something failed").ToJObject();

            Assert.Equal(300, (int)json["resyncAfterSeconds"]);
            Assert.Single((JArray)json["children"]);
        }
    }
}
