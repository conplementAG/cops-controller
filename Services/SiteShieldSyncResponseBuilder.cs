using System;
using System.Collections.Generic;
using System.Globalization;
using ConplementAG.CopsController.Models;
using Microsoft.Extensions.Options;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Builds the sync response for a CopsTraefikSiteShieldMiddleware. Pure, no I/O.
    ///
    /// The status has to be deterministic for unchanged inputs: metacontroller re-syncs the parent after writing its
    /// status, so a status which differs on every sync (e.g. a sync timestamp) would cause an endless sync loop
    /// against the Akamai API.
    /// </summary>
    public class SiteShieldSyncResponseBuilder
    {
        private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        private readonly TimeProvider _timeProvider;
        private readonly SiteShieldOptions _options;

        public SiteShieldSyncResponseBuilder(TimeProvider timeProvider, IOptions<SiteShieldOptions> options)
        {
            _timeProvider = timeProvider ?? TimeProvider.System;
            _options = options?.Value ?? new SiteShieldOptions();
        }

        public SiteShieldSyncResponse BuildSuccess(CopsTraefikSiteShieldMiddleware parent, TraefikMiddleware observedChild, AkamaiSiteShieldMap map)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            var additionalSourceRanges = parent.Spec?.AdditionalSourceRanges;

            var invalid = SourceRanges.FindInvalid(additionalSourceRanges);
            if (invalid.Length > 0)
            {
                // only a spec change can fix this, and a spec change triggers a sync anyway: no timed retry
                return BuildError(parent, observedChild, $"spec.additionalSourceRanges contains invalid entries: {string.Join(", ", invalid)}", retry: false);
            }

            var sourceRange = SourceRanges.Union(map.CurrentCidrs, map.ProposedCidrs, additionalSourceRanges);
            if (sourceRange.Length == 0)
            {
                // an empty sourceRange is rejected by Traefik and would break the routers using the middleware
                return BuildError(parent, observedChild, $"Akamai SiteShield map {map.Id} returned no CIDRs");
            }

            var child = TraefikMiddleware.IpAllowList(parent.Metadata.Name, parent.Metadata.Namespace, sourceRange, parent.Spec?.IpStrategy);

            var previousChange = parent.Status?.LastCidrChange;
            var unchanged = observedChild != null && SourceRanges.SequenceEqual(observedChild.Spec?.IpAllowList?.SourceRange, sourceRange);
            var lastCidrChange = unchanged && !string.IsNullOrEmpty(previousChange) ? previousChange : Now();

            var message = string.IsNullOrEmpty(map.MapAlias)
                ? $"Middleware synced from Akamai SiteShield map {map.Id}"
                : $"Middleware synced from Akamai SiteShield map {map.Id} ({map.MapAlias})";

            return new SiteShieldSyncResponse
            {
                Children = new List<TraefikMiddleware> { child },
                Status = new CopsTraefikSiteShieldMiddlewareStatus
                {
                    State = CopsTraefikSiteShieldMiddlewareStatus.StateReady,
                    Message = message,
                    MapId = map.Id,
                    MapAlias = map.MapAlias,
                    CidrCount = sourceRange.Length,
                    Acknowledged = map.Acknowledged,
                    LastCidrChange = lastCidrChange,
                    ObservedGeneration = parent.Metadata?.Generation
                }
            };
        }

        /// <summary>
        /// Error response: the observed Middleware is returned unchanged (metacontroller deletes every observed child
        /// missing from the response, and a transient Akamai outage must never drop the allow list), the previous
        /// status values are carried over and the state is set to Error with the given stable message.
        /// </summary>
        public SiteShieldSyncResponse BuildError(CopsTraefikSiteShieldMiddleware parent, TraefikMiddleware observedChild, string stableMessage, bool retry = true)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            var response = new SiteShieldSyncResponse
            {
                Status = new CopsTraefikSiteShieldMiddlewareStatus
                {
                    State = CopsTraefikSiteShieldMiddlewareStatus.StateError,
                    Message = stableMessage,
                    MapId = parent.Spec?.MapId,
                    MapAlias = parent.Status?.MapAlias,
                    CidrCount = observedChild?.Spec?.IpAllowList?.SourceRange?.Length ?? parent.Status?.CidrCount,
                    Acknowledged = parent.Status?.Acknowledged,
                    LastCidrChange = parent.Status?.LastCidrChange,
                    ObservedGeneration = parent.Metadata?.Generation
                },
                ResyncAfterSeconds = retry ? _options.ErrorResyncAfterSeconds : (int?)null
            };

            if (observedChild != null)
            {
                response.Children.Add(observedChild);
            }

            return response;
        }

        private string Now() => _timeProvider.GetUtcNow().ToString(TimestampFormat, CultureInfo.InvariantCulture);
    }
}
