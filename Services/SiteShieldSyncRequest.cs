using System;
using ConplementAG.CopsController.Models;
using Newtonsoft.Json.Linq;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// The parts of a metacontroller CompositeController sync request which are relevant for the siteshield sync.
    /// </summary>
    public sealed class SiteShieldSyncRequest
    {
        private SiteShieldSyncRequest(CopsTraefikSiteShieldMiddleware parent, TraefikMiddleware observedChild)
        {
            Parent = parent;
            ObservedChild = observedChild;
        }

        public CopsTraefikSiteShieldMiddleware Parent { get; }

        /// <summary>The Middleware currently existing for the parent, or null if none exists yet.</summary>
        public TraefikMiddleware ObservedChild { get; }

        public static SiteShieldSyncRequest Parse(JObject request)
        {
            if (request == null)
            {
                throw new ArgumentException("Sync request body is empty");
            }

            if (!(request["parent"] is JObject parentObject))
            {
                throw new ArgumentException("Sync request contains no parent object");
            }

            var kind = parentObject["kind"]?.ToString();
            if (!string.Equals(kind, CopsTraefikSiteShieldMiddleware.KindName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Unknown resource of kind {kind}, expected {CopsTraefikSiteShieldMiddleware.KindName}");
            }

            var parent = CopsTraefikSiteShieldMiddleware.FromJson(parentObject.ToString());

            if (string.IsNullOrEmpty(parent.Metadata?.Name) || string.IsNullOrEmpty(parent.Metadata?.Namespace))
            {
                throw new ArgumentException($"{CopsTraefikSiteShieldMiddleware.KindName} has no metadata.name or metadata.namespace");
            }

            if (parent.Spec == null)
            {
                throw new ArgumentException($"{CopsTraefikSiteShieldMiddleware.KindName} {parent.Metadata.Namespace}/{parent.Metadata.Name} has no spec");
            }

            TraefikMiddleware observedChild = null;

            if (request["children"]?[TraefikMiddleware.MetacontrollerChildKey] is JObject middlewares)
            {
                // hook version v1 keys children of the same scope by name, v2 by namespace/name
                var childToken = middlewares[parent.Metadata.Name] ?? middlewares[$"{parent.Metadata.Namespace}/{parent.Metadata.Name}"];

                if (childToken is JObject childObject)
                {
                    observedChild = TraefikMiddleware.FromJson(childObject.ToString());
                }
            }

            return new SiteShieldSyncRequest(parent, observedChild);
        }
    }
}
