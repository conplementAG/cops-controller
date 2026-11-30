using System;
using System.Net;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Expected failure of a CopsTraefikSiteShieldMiddleware sync. The message is reported in the resource status,
    /// so it must be stable: no timestamps, request ids or raw transport error texts.
    /// </summary>
    public class SiteShieldException : Exception
    {
        public SiteShieldException(string message) : base(message)
        {
        }

        public SiteShieldException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    public class AkamaiCredentialsException : SiteShieldException
    {
        public AkamaiCredentialsException(string message) : base(message)
        {
        }

        public AkamaiCredentialsException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    public class AkamaiSiteShieldApiException : SiteShieldException
    {
        public AkamaiSiteShieldApiException(string message, HttpStatusCode? statusCode = null, Exception innerException = null, string responseBody = null) : base(message, innerException)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }

        public HttpStatusCode? StatusCode { get; }

        /// <summary>
        /// Body of the Akamai error response (truncated), for the logs only: it explains e.g. why a 401 happened,
        /// but may differ per request and therefore never becomes part of the resource status.
        /// </summary>
        public string ResponseBody { get; }
    }
}
