using ConplementAG.CopsController.Models;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class SiteShieldSyncResponseBuilderTests
    {
        [Fact]
        public void BuildSuccess_CreatesMiddlewareNextToParentWithMergedSourceRange()
        {
            var response = TestData.Builder().BuildSuccess(TestData.Parent(), null, TestData.Map());

            var child = Assert.Single(response.Children);
            Assert.Equal("traefik.io/v1alpha1", child.ApiVersion);
            Assert.Equal("Middleware", child.Kind);
            Assert.Equal("siteshield", child.Metadata.Name);
            Assert.Equal("myapp", child.Metadata.Namespace);
            Assert.Equal(TestData.DefaultSourceRange, child.Spec.IpAllowList.SourceRange);
            Assert.Null(child.Spec.IpAllowList.IpStrategy);

            Assert.Equal(CopsTraefikSiteShieldMiddlewareStatus.StateReady, response.Status.State);
            Assert.Equal("Middleware synced from Akamai SiteShield map 12345 (prod-map)", response.Status.Message);
            Assert.Equal(12345, response.Status.MapId);
            Assert.Equal("prod-map", response.Status.MapAlias);
            Assert.Equal(3, response.Status.CidrCount);
            Assert.True(response.Status.Acknowledged);
            Assert.Equal(TestData.NowAsStatusTimestamp, response.Status.LastCidrChange);
            Assert.Equal(3, response.Status.ObservedGeneration);
            Assert.Null(response.ResyncAfterSeconds);
        }

        [Fact]
        public void BuildSuccess_WithoutMapAlias_UsesShortMessage()
        {
            var response = TestData.Builder().BuildSuccess(TestData.Parent(), null, TestData.Map(mapAlias: null));

            Assert.Equal("Middleware synced from Akamai SiteShield map 12345", response.Status.Message);
        }

        [Fact]
        public void BuildSuccess_IncludesAdditionalSourceRangesAndPassesIpStrategyThrough()
        {
            var ipStrategy = new TraefikIpStrategy { Depth = 2, ExcludedIPs = new[] { "10.0.0.1" } };
            var parent = TestData.Parent(additionalSourceRanges: new[] { "10.0.0.0/8", " 2.16.0.0/13 " }, ipStrategy: ipStrategy);

            var response = TestData.Builder().BuildSuccess(parent, null, TestData.Map());

            var child = Assert.Single(response.Children);
            Assert.Equal(new[] { "10.0.0.0/8", "104.64.0.0/10", "2.16.0.0/13", "23.0.0.0/12" }, child.Spec.IpAllowList.SourceRange);
            Assert.Same(ipStrategy, child.Spec.IpAllowList.IpStrategy);
            Assert.Equal(4, response.Status.CidrCount);
        }

        [Fact]
        public void BuildSuccess_CarriesLastCidrChangeOverWhenSourceRangeIsUnchanged()
        {
            var parent = TestData.Parent(status: new CopsTraefikSiteShieldMiddlewareStatus { LastCidrChange = "2026-01-01T00:00:00Z" });
            var observedChild = TestData.ObservedChild(TestData.DefaultSourceRange);

            var response = TestData.Builder().BuildSuccess(parent, observedChild, TestData.Map());

            Assert.Equal("2026-01-01T00:00:00Z", response.Status.LastCidrChange);
        }

        [Fact]
        public void BuildSuccess_SetsNewLastCidrChangeWhenSourceRangeChanged()
        {
            var parent = TestData.Parent(status: new CopsTraefikSiteShieldMiddlewareStatus { LastCidrChange = "2026-01-01T00:00:00Z" });
            var observedChild = TestData.ObservedChild(new[] { "1.2.3.4/32" });

            var response = TestData.Builder().BuildSuccess(parent, observedChild, TestData.Map());

            Assert.Equal(TestData.NowAsStatusTimestamp, response.Status.LastCidrChange);
        }

        [Fact]
        public void BuildSuccess_SetsNewLastCidrChangeWhenNoPreviousValueExists()
        {
            var observedChild = TestData.ObservedChild(TestData.DefaultSourceRange);

            var response = TestData.Builder().BuildSuccess(TestData.Parent(), observedChild, TestData.Map());

            Assert.Equal(TestData.NowAsStatusTimestamp, response.Status.LastCidrChange);
        }

        [Fact]
        public void BuildSuccess_WithInvalidAdditionalSourceRanges_ReportsErrorWithoutRetry()
        {
            var parent = TestData.Parent(additionalSourceRanges: new[] { "zzz", "10.0.0.0/8", "abc" });
            var observedChild = TestData.ObservedChild();

            var response = TestData.Builder().BuildSuccess(parent, observedChild, TestData.Map());

            Assert.Equal(CopsTraefikSiteShieldMiddlewareStatus.StateError, response.Status.State);
            Assert.Equal("spec.additionalSourceRanges contains invalid entries: abc, zzz", response.Status.Message);
            Assert.Null(response.ResyncAfterSeconds);
            Assert.Same(observedChild, Assert.Single(response.Children));
        }

        [Fact]
        public void BuildSuccess_WithoutAnyCidrs_ReportsErrorWithRetry()
        {
            var map = new AkamaiSiteShieldMap { Id = 12345, MapAlias = "prod-map", CurrentCidrs = new string[0], ProposedCidrs = null };
            var observedChild = TestData.ObservedChild();

            var response = TestData.Builder(errorResyncAfterSeconds: 42).BuildSuccess(TestData.Parent(), observedChild, map);

            Assert.Equal(CopsTraefikSiteShieldMiddlewareStatus.StateError, response.Status.State);
            Assert.Equal("Akamai SiteShield map 12345 returned no CIDRs", response.Status.Message);
            Assert.Equal(42, response.ResyncAfterSeconds);
            Assert.Same(observedChild, Assert.Single(response.Children));
        }

        [Fact]
        public void BuildError_KeepsObservedChildAndPreviousStatusValues()
        {
            var previousStatus = new CopsTraefikSiteShieldMiddlewareStatus
            {
                State = CopsTraefikSiteShieldMiddlewareStatus.StateReady,
                MapAlias = "prod-map",
                Acknowledged = false,
                LastCidrChange = "2026-01-01T00:00:00Z",
                CidrCount = 99
            };
            var parent = TestData.Parent(status: previousStatus);
            var observedChild = TestData.ObservedChild();

            var response = TestData.Builder(errorResyncAfterSeconds: 123).BuildError(parent, observedChild, "something failed");

            Assert.Same(observedChild, Assert.Single(response.Children));
            Assert.Equal(CopsTraefikSiteShieldMiddlewareStatus.StateError, response.Status.State);
            Assert.Equal("something failed", response.Status.Message);
            Assert.Equal(12345, response.Status.MapId);
            Assert.Equal("prod-map", response.Status.MapAlias);
            Assert.False(response.Status.Acknowledged);
            Assert.Equal("2026-01-01T00:00:00Z", response.Status.LastCidrChange);
            Assert.Equal(2, response.Status.CidrCount);
            Assert.Equal(3, response.Status.ObservedGeneration);
            Assert.Equal(123, response.ResyncAfterSeconds);
        }

        [Fact]
        public void BuildError_WithoutObservedChild_ReturnsNoChildren()
        {
            var response = TestData.Builder().BuildError(TestData.Parent(), null, "something failed");

            Assert.Empty(response.Children);
            Assert.Null(response.Status.CidrCount);
            Assert.Null(response.Status.MapAlias);
            Assert.Null(response.Status.LastCidrChange);
            Assert.Equal(300, response.ResyncAfterSeconds);
        }

        [Fact]
        public void BuildError_WithoutRetry_HasNoResync()
        {
            var response = TestData.Builder().BuildError(TestData.Parent(), null, "something failed", retry: false);

            Assert.Null(response.ResyncAfterSeconds);
        }

        [Fact]
        public void BuildSuccess_IsDeterministicForUnchangedInputs()
        {
            var previous = TestData.Builder().BuildSuccess(TestData.Parent(), null, TestData.Map());
            var parent = TestData.Parent(status: previous.Status);
            var observedChild = previous.Children[0];

            var next = TestData.Builder().BuildSuccess(parent, observedChild, TestData.Map());

            Assert.Equal(previous.ToJObject().ToString(), next.ToJObject().ToString());
        }
    }
}
