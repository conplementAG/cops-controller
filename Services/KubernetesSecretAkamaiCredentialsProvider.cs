using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Options;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Reads the Akamai credentials from the secret with the configured fixed name in the namespace of the
    /// CopsTraefikSiteShieldMiddleware. No caching: one GET per sync keeps credential rotation instant.
    /// </summary>
    public class KubernetesSecretAkamaiCredentialsProvider : IAkamaiCredentialsProvider
    {
        private readonly IKubernetesSecretReader _secretReader;
        private readonly SiteShieldOptions _options;

        public KubernetesSecretAkamaiCredentialsProvider(IKubernetesSecretReader secretReader, IOptions<SiteShieldOptions> options)
        {
            _secretReader = secretReader ?? throw new ArgumentNullException(nameof(secretReader));
            _options = options?.Value ?? new SiteShieldOptions();
        }

        public async Task<AkamaiCredentials> GetCredentialsAsync(string @namespace, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(@namespace))
            {
                throw new ArgumentException("Namespace is required", nameof(@namespace));
            }

            var name = _options.CredentialsSecretName;
            V1Secret secret;

            // The KubernetesClient default timeout (100s) exceeds the webhook timeout of the CompositeController, so the
            // read is bounded like the Akamai request (see Startup). A cancellation of the hook itself is passed on as is.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));

            try
            {
                secret = await _secretReader.ReadAsync(name, @namespace, timeout.Token);
            }
            catch (OperationCanceledException ex) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new AkamaiCredentialsException($"Reading credentials secret {@namespace}/{name} timed out after {_options.RequestTimeoutSeconds}s", ex);
            }
            catch (HttpOperationException ex) when (ex.Response?.StatusCode == HttpStatusCode.NotFound)
            {
                throw new AkamaiCredentialsException($"Credentials secret {@namespace}/{name} not found; create it in the namespace of the {CopsTraefikSiteShieldMiddleware.KindName}", ex);
            }
            catch (HttpOperationException ex) when (ex.Response?.StatusCode == HttpStatusCode.Forbidden || ex.Response?.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new AkamaiCredentialsException($"Access to credentials secret {@namespace}/{name} denied (HTTP {(int)ex.Response.StatusCode}); check the cops-controller ClusterRole and ClusterRoleBinding", ex);
            }
            catch (HttpOperationException ex)
            {
                var statusCode = ex.Response != null ? (int)ex.Response.StatusCode : 0;
                throw new AkamaiCredentialsException($"Reading credentials secret {@namespace}/{name} failed (HTTP {statusCode})", ex);
            }

            return AkamaiCredentials.FromSecretData(secret?.Data, @namespace, name);
        }
    }
}
