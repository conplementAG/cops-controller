namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Configuration of the CopsTraefikSiteShieldMiddleware sync, bound to the "CopsController:SiteShield" section
    /// (environment variables CopsController__SiteShield__*).
    /// </summary>
    public class SiteShieldOptions
    {
        public const string SectionName = "CopsController:SiteShield";

        /// <summary>
        /// Fixed name of the secret holding the Akamai EdgeGrid credentials. It is read from the namespace of the
        /// CopsTraefikSiteShieldMiddleware; the ClusterRole of the controller only allows reading secrets with this name.
        /// </summary>
        public string CredentialsSecretName { get; set; } = "akamai-siteshield-credentials";

        /// <summary>Delay until metacontroller re-syncs a resource whose last sync failed.</summary>
        public int ErrorResyncAfterSeconds { get; set; } = 300;

        /// <summary>
        /// Timeout of each request of a sync (credentials secret read, Akamai API call). Must stay below the webhook
        /// timeout of the CompositeController.
        /// </summary>
        public int RequestTimeoutSeconds { get; set; } = 20;
    }
}
