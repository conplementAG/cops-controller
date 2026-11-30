using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;

namespace ConplementAG.CopsController.Services
{
    public interface IAkamaiSiteShieldClient
    {
        /// <summary>Fetches a Site Shield map (GET /siteshield/v1/maps/{mapId}).</summary>
        /// <exception cref="AkamaiSiteShieldApiException">The API answered with an error or an unexpected body.</exception>
        Task<AkamaiSiteShieldMap> GetMapAsync(AkamaiCredentials credentials, long mapId, CancellationToken cancellationToken);
    }
}
