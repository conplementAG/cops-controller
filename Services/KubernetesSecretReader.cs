using System;
using System.Threading;
using System.Threading.Tasks;
using k8s;
using k8s.Models;

namespace ConplementAG.CopsController.Services
{
    public class KubernetesSecretReader : IKubernetesSecretReader
    {
        private readonly IKubernetes _kubernetes;

        public KubernetesSecretReader(IKubernetes kubernetes)
        {
            _kubernetes = kubernetes ?? throw new ArgumentNullException(nameof(kubernetes));
        }

        public Task<V1Secret> ReadAsync(string name, string @namespace, CancellationToken cancellationToken)
        {
            return _kubernetes.CoreV1.ReadNamespacedSecretAsync(name, @namespace, cancellationToken: cancellationToken);
        }
    }
}
