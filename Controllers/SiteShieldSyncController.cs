using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Services;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Serilog;

namespace ConplementAG.CopsController.Controllers
{
    /// <summary>
    /// Metacontroller sync hook of the CompositeController for CopsTraefikSiteShieldMiddleware resources.
    /// </summary>
    [Route("api/siteshield")]
    [ApiController]
    public class SiteShieldSyncController : ControllerBase
    {
        private readonly IAkamaiCredentialsProvider _credentialsProvider;
        private readonly IAkamaiSiteShieldClient _siteShieldClient;
        private readonly SiteShieldSyncResponseBuilder _responseBuilder;

        public SiteShieldSyncController(IAkamaiCredentialsProvider credentialsProvider, IAkamaiSiteShieldClient siteShieldClient, SiteShieldSyncResponseBuilder responseBuilder)
        {
            _credentialsProvider = credentialsProvider;
            _siteShieldClient = siteShieldClient;
            _responseBuilder = responseBuilder;
        }

        [HttpGet]
        public ActionResult<string> Get()
        {
            return "I am alive.";
        }

        [HttpPost("sync")]
        public async Task<IActionResult> Sync([FromBody] JObject value, CancellationToken cancellationToken)
        {
            try
            {
                Log.Verbose("REQUEST===============================" + value?.ToString(Newtonsoft.Json.Formatting.Indented));

                var request = SiteShieldSyncRequest.Parse(value);
                var response = await SyncAsync(request, cancellationToken);
                var json = response.ToJObject();

                Log.Verbose("RESPONSE===============================" + json.ToString(Newtonsoft.Json.Formatting.Indented));
                return Ok(json);
            }
            catch (Exception ex)
            {
                if (value?["parent"] is JObject parent)
                {
                    Log.Error(ex, $"Error while handling Cops Resource {parent["kind"]}, {parent["metadata"]?["namespace"]}/{parent["metadata"]?["name"]}");
                }
                else
                {
                    Log.Error(ex, "Error while handling unknown resource type. Here is the entire value object dump: " + value);
                }
            }

            return StatusCode((int)HttpStatusCode.InternalServerError);
        }

        /// <summary>
        /// Failures of the secret lookup or the Akamai call are reported in the resource status (HTTP 200), keeping
        /// the existing Middleware untouched. Only malformed requests end up as HTTP 500.
        /// </summary>
        private async Task<SiteShieldSyncResponse> SyncAsync(SiteShieldSyncRequest request, CancellationToken cancellationToken)
        {
            var parent = request.Parent;
            var resourceName = $"{parent.Metadata.Namespace}/{parent.Metadata.Name}";

            try
            {
                var credentials = await _credentialsProvider.GetCredentialsAsync(parent.Metadata.Namespace, cancellationToken);
                var map = await _siteShieldClient.GetMapAsync(credentials, parent.Spec.MapId, cancellationToken);

                var response = _responseBuilder.BuildSuccess(parent, request.ObservedChild, map);
                Log.Information($"Synced {parent.Kind} {resourceName}: {response.Status.Message}");
                return response;
            }
            catch (SiteShieldException ex)
            {
                var detail = ex is AkamaiSiteShieldApiException apiException && !string.IsNullOrWhiteSpace(apiException.ResponseBody)
                    ? $" Akamai response: {apiException.ResponseBody}"
                    : string.Empty;

                Log.Error(ex, $"Sync of {parent.Kind} {resourceName} failed: {ex.Message}{detail}");
                return _responseBuilder.BuildError(parent, request.ObservedChild, ex.Message);
            }
            catch (Exception ex)
            {
                // transport errors, timeouts, ...: the status message must stay stable, so only the exception type is reported
                Log.Error(ex, $"Sync of {parent.Kind} {resourceName} failed unexpectedly");
                return _responseBuilder.BuildError(parent, request.ObservedChild, $"Akamai SiteShield sync failed: {ex.GetType().Name}");
            }
        }
    }
}
