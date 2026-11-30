using Newtonsoft.Json;

namespace ConplementAG.CopsController.Models
{
    /// <summary>
    /// Parent resource of the siteshield CompositeController. Namespaced: the generated Traefik Middleware and the
    /// Akamai credentials secret live in the same namespace as this resource.
    /// </summary>
    public class CopsTraefikSiteShieldMiddleware
    {
        public const string KindName = "CopsTraefikSiteShieldMiddleware";

        [JsonProperty("apiVersion")]
        public string ApiVersion { get; set; }

        [JsonProperty("kind")]
        public string Kind { get; set; }

        [JsonProperty("metadata")]
        public CopsTraefikSiteShieldMiddlewareMetadata Metadata { get; set; }

        [JsonProperty("spec")]
        public CopsTraefikSiteShieldMiddlewareSpec Spec { get; set; }

        [JsonProperty("status")]
        public CopsTraefikSiteShieldMiddlewareStatus Status { get; set; }

        public static CopsTraefikSiteShieldMiddleware FromJson(string json) => JsonConvert.DeserializeObject<CopsTraefikSiteShieldMiddleware>(json, Converter.Settings);
    }

    public class CopsTraefikSiteShieldMiddlewareMetadata
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("namespace")]
        public string Namespace { get; set; }

        [JsonProperty("generation")]
        public long? Generation { get; set; }
    }

    public class CopsTraefikSiteShieldMiddlewareSpec
    {
        [JsonProperty("mapId")]
        public long MapId { get; set; }

        [JsonProperty("additionalSourceRanges")]
        public string[] AdditionalSourceRanges { get; set; }

        [JsonProperty("ipStrategy")]
        public TraefikIpStrategy IpStrategy { get; set; }
    }

    /// <summary>
    /// Status written by metacontroller from the sync hook response. Every property here must also exist in the
    /// status schema of the CRD (deployment/crds/copstraefiksiteshieldmiddleware.crd.yaml), otherwise the api server
    /// prunes it and the stored status never equals the returned one.
    /// </summary>
    public class CopsTraefikSiteShieldMiddlewareStatus
    {
        public const string StateReady = "Ready";
        public const string StateError = "Error";

        [JsonProperty("state")]
        public string State { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        [JsonProperty("mapId")]
        public long? MapId { get; set; }

        [JsonProperty("mapAlias")]
        public string MapAlias { get; set; }

        [JsonProperty("cidrCount")]
        public int? CidrCount { get; set; }

        [JsonProperty("acknowledged")]
        public bool? Acknowledged { get; set; }

        /// <summary>
        /// RFC3339 timestamp (seconds precision) of the last change of the generated sourceRange. Kept as a string on
        /// purpose, so that it is carried over between syncs byte for byte.
        /// </summary>
        [JsonProperty("lastCidrChange")]
        public string LastCidrChange { get; set; }

        [JsonProperty("observedGeneration")]
        public long? ObservedGeneration { get; set; }
    }
}
