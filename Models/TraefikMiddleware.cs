using Newtonsoft.Json;

namespace ConplementAG.CopsController.Models
{
    /// <summary>
    /// Child resource generated for a CopsTraefikSiteShieldMiddleware: a Traefik Middleware of type ipAllowList.
    /// Metadata intentionally only contains name and namespace, so that an observed child re-emitted from a sync
    /// request never carries uid, resourceVersion or managedFields.
    /// </summary>
    public class TraefikMiddleware
    {
        public const string ApiVersionValue = "traefik.io/v1alpha1";
        public const string KindValue = "Middleware";

        /// <summary>Key of this child type in the "children" map of the metacontroller sync request.</summary>
        public const string MetacontrollerChildKey = "Middleware.traefik.io/v1alpha1";

        [JsonProperty("apiVersion")]
        public string ApiVersion { get; set; }

        [JsonProperty("kind")]
        public string Kind { get; set; }

        [JsonProperty("metadata")]
        public K8sMetadata Metadata { get; set; }

        [JsonProperty("spec")]
        public TraefikMiddlewareSpec Spec { get; set; }

        public static TraefikMiddleware IpAllowList(string name, string @namespace, string[] sourceRange, TraefikIpStrategy ipStrategy = null)
        {
            return new TraefikMiddleware
            {
                ApiVersion = ApiVersionValue,
                Kind = KindValue,
                Metadata = new K8sMetadata { Name = name, Namespace = @namespace },
                Spec = new TraefikMiddlewareSpec
                {
                    IpAllowList = new TraefikIpAllowList
                    {
                        SourceRange = sourceRange,
                        IpStrategy = ipStrategy
                    }
                }
            };
        }

        public static TraefikMiddleware FromJson(string json) => JsonConvert.DeserializeObject<TraefikMiddleware>(json, Converter.Settings);
    }

    public class TraefikMiddlewareSpec
    {
        [JsonProperty("ipAllowList")]
        public TraefikIpAllowList IpAllowList { get; set; }
    }

    public class TraefikIpAllowList
    {
        [JsonProperty("sourceRange")]
        public string[] SourceRange { get; set; }

        [JsonProperty("ipStrategy", NullValueHandling = NullValueHandling.Ignore)]
        public TraefikIpStrategy IpStrategy { get; set; }
    }

    /// <summary>
    /// Traefik ipStrategy. Shared between the CR spec and the generated Middleware, the shape is identical.
    /// </summary>
    public class TraefikIpStrategy
    {
        [JsonProperty("depth", NullValueHandling = NullValueHandling.Ignore)]
        public int? Depth { get; set; }

        [JsonProperty("excludedIPs", NullValueHandling = NullValueHandling.Ignore)]
        public string[] ExcludedIPs { get; set; }

        [JsonProperty("ipv6Subnet", NullValueHandling = NullValueHandling.Ignore)]
        public int? Ipv6Subnet { get; set; }
    }
}
