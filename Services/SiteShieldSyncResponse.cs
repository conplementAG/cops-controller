using System.Collections.Generic;
using ConplementAG.CopsController.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Response of the metacontroller sync hook for a CopsTraefikSiteShieldMiddleware.
    /// </summary>
    public sealed class SiteShieldSyncResponse
    {
        // Null members are dropped: the api server prunes them from the stored status anyway, so a status containing
        // nulls would never be equal to the stored one and metacontroller would write it (and re-sync) on every sync.
        private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });

        [JsonProperty("status")]
        public CopsTraefikSiteShieldMiddlewareStatus Status { get; set; }

        [JsonProperty("children")]
        public List<TraefikMiddleware> Children { get; set; } = new List<TraefikMiddleware>();

        /// <summary>One-time delay after which metacontroller re-syncs this parent (used for faster retries after failures).</summary>
        [JsonProperty("resyncAfterSeconds")]
        public int? ResyncAfterSeconds { get; set; }

        public JObject ToJObject() => JObject.FromObject(this, Serializer);
    }
}
