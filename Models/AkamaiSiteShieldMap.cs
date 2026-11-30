using Newtonsoft.Json;

namespace ConplementAG.CopsController.Models
{
    /// <summary>
    /// Response of GET /siteshield/v1/maps/{id} of the Akamai Site Shield API (only the fields used here).
    /// </summary>
    public class AkamaiSiteShieldMap
    {
        [JsonProperty("id")]
        public long? Id { get; set; }

        [JsonProperty("mapAlias")]
        public string MapAlias { get; set; }

        [JsonProperty("ruleName")]
        public string RuleName { get; set; }

        /// <summary>CIDR blocks currently in use by the map.</summary>
        [JsonProperty("currentCidrs")]
        public string[] CurrentCidrs { get; set; }

        /// <summary>CIDR blocks proposed by Akamai, which become current once acknowledged.</summary>
        [JsonProperty("proposedCidrs")]
        public string[] ProposedCidrs { get; set; }

        [JsonProperty("acknowledged")]
        public bool? Acknowledged { get; set; }

        /// <summary>Epoch milliseconds until which the proposed CIDRs have to be acknowledged.</summary>
        [JsonProperty("acknowledgeRequiredBy")]
        public long? AcknowledgeRequiredBy { get; set; }

        [JsonProperty("latestTicketId")]
        public long? LatestTicketId { get; set; }
    }
}
