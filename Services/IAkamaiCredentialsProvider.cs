using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;

namespace ConplementAG.CopsController.Services
{
    public interface IAkamaiCredentialsProvider
    {
        /// <summary>Loads the Akamai credentials to use for resources in the given namespace.</summary>
        /// <exception cref="AkamaiCredentialsException">The secret is missing, not readable or incomplete.</exception>
        Task<AkamaiCredentials> GetCredentialsAsync(string @namespace, CancellationToken cancellationToken);
    }
}
