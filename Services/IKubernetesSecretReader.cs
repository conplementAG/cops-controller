using System.Threading;
using System.Threading.Tasks;
using k8s.Models;

namespace ConplementAG.CopsController.Services
{
    /// <summary>Thin seam over the Kubernetes client, so that the credentials provider can be tested without a cluster.</summary>
    public interface IKubernetesSecretReader
    {
        /// <summary>Reads a secret; throws k8s.Autorest.HttpOperationException on api errors (404, 403, ...).</summary>
        Task<V1Secret> ReadAsync(string name, string @namespace, CancellationToken cancellationToken);
    }
}
