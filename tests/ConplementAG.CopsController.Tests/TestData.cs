using System;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Microsoft.Extensions.Options;

namespace ConplementAG.CopsController.Tests
{
    internal static class TestData
    {
        public static readonly DateTimeOffset Now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        public const string NowAsStatusTimestamp = "2026-11-30T12:00:00Z";

        public static CopsTraefikSiteShieldMiddleware Parent(
            string[] additionalSourceRanges = null,
            TraefikIpStrategy ipStrategy = null,
            CopsTraefikSiteShieldMiddlewareStatus status = null,
            long mapId = 12345)
        {
            return new CopsTraefikSiteShieldMiddleware
            {
                ApiVersion = "coreops.conplement.cloud/v1",
                Kind = CopsTraefikSiteShieldMiddleware.KindName,
                Metadata = new CopsTraefikSiteShieldMiddlewareMetadata { Name = "siteshield", Namespace = "myapp", Generation = 3 },
                Spec = new CopsTraefikSiteShieldMiddlewareSpec
                {
                    MapId = mapId,
                    AdditionalSourceRanges = additionalSourceRanges,
                    IpStrategy = ipStrategy
                },
                Status = status
            };
        }

        public static AkamaiSiteShieldMap Map(string[] currentCidrs = null, string[] proposedCidrs = null, string mapAlias = "prod-map")
        {
            return new AkamaiSiteShieldMap
            {
                Id = 12345,
                MapAlias = mapAlias,
                RuleName = "s12345.akamaiedge.net",
                CurrentCidrs = currentCidrs ?? new[] { "23.0.0.0/12", "2.16.0.0/13" },
                ProposedCidrs = proposedCidrs ?? new[] { "23.0.0.0/12", "104.64.0.0/10" },
                Acknowledged = true
            };
        }

        /// <summary>The sorted union of the default Map() CIDRs.</summary>
        public static readonly string[] DefaultSourceRange = { "104.64.0.0/10", "2.16.0.0/13", "23.0.0.0/12" };

        public static TraefikMiddleware ObservedChild(string[] sourceRange = null)
        {
            return TraefikMiddleware.IpAllowList("siteshield", "myapp", sourceRange ?? new[] { "1.2.3.4/32", "5.6.7.8/32" });
        }

        public static SiteShieldSyncResponseBuilder Builder(int errorResyncAfterSeconds = 300)
        {
            return new SiteShieldSyncResponseBuilder(new FixedTimeProvider(Now), Options.Create(new SiteShieldOptions { ErrorResyncAfterSeconds = errorResyncAfterSeconds }));
        }

        private sealed class FixedTimeProvider : TimeProvider
        {
            private readonly DateTimeOffset _now;

            public FixedTimeProvider(DateTimeOffset now)
            {
                _now = now;
            }

            public override DateTimeOffset GetUtcNow() => _now;
        }
    }
}
