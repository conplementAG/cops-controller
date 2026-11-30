using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    /// <summary>
    /// Pins <see cref="EdgeGridRequestSigner"/> to the official EdgeGrid test vectors shipped with Akamai's reference
    /// client (AkamaiOPEN-edgegrid-python, akamai/edgegrid/test/testdata.json and testcases.json). Only the cases
    /// without signed custom headers are used, because this signer never includes headers in the signature.
    /// </summary>
    public class EdgeGridOfficialVectorTests
    {
        private const string Host = "akaa-baseurl-xxxxxxxxxxx-xxxxxxxxxxxxx.luna.akamaiapis.net";
        private const int MaxBody = 2048;

        private static readonly AkamaiCredentials Credentials = new AkamaiCredentials(
            Host,
            "akab-client-token-xxx-xxxxxxxxxxxxxxxx",
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx=",
            "akab-access-token-xxx-xxxxxxxxxxxxxxxx");

        private static readonly DateTimeOffset Timestamp = new DateTimeOffset(2014, 3, 21, 19, 34, 21, TimeSpan.Zero);
        private const string Nonce = "nonce-xx-xxxx-xxxx-xxxx-xxxxxxxxxxxx";

        private const string ExpectedPrefix = "EG1-HMAC-SHA256 client_token=akab-client-token-xxx-xxxxxxxxxxxxxxxx;access_token=akab-access-token-xxx-xxxxxxxxxxxxxxxx;timestamp=20140321T19:34:21+0000;nonce=nonce-xx-xxxx-xxxx-xxxx-xxxxxxxxxxxx;signature=";

        private static async Task<string> SignAsync(string method, string path, string body)
        {
            var request = new HttpRequestMessage(new HttpMethod(method), "https://" + Host + path);
            if (body != null)
            {
                request.Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body));
            }

            await EdgeGridRequestSigner.SignAsync(request, Credentials, Timestamp, Nonce, MaxBody);
            return string.Join(" ", request.Headers.GetValues("Authorization"));
        }

        [Theory]
        [InlineData("simple GET", "GET", "/", null, "tL+y4hxyHxgWVD30X3pWnGKHcPzmrIF+LThiAOhMxYU=")]
        [InlineData("GET with querystring", "GET", "/testapi/v1/t1?p1=1&p2=2", null, "hKDH1UlnQySSHjvIcZpDMbQHihTQ0XyVAKZaApabdeA=")]
        [InlineData("POST inside limit", "POST", "/testapi/v1/t3", "datadatadatadatadatadatadatadata", "hXm4iCxtpN22m4cbZb4lVLW5rhX8Ca82vCFqXzSTPe4=")]
        [InlineData("POST empty body", "POST", "/testapi/v1/t6", "", "1gEDxeQGD5GovIkJJGcBaKnZ+VaPtrc4qBUHixjsPCQ=")]
        [InlineData("PUT test", "PUT", "/testapi/v1/t6", "PPPPPPPPPPPPPPPPPPPPPPPPPPPPPPP", "GNBWEYSEWOLtu+7dD52da2C39aX/Jchpon3K/AmBqBU=")]
        [InlineData("PATCH test", "PATCH", "/testapi/v1/t6", "PPPPPPPPPPPPPPPPPPPPPPPPPPPPPPP", "JIl05ImY1AOnMtmw+9LKgaFA8mnzsEKabbnHmI8LsQ4=")]
        [InlineData("GET with query params", "GET", "/testapi/v1/configs/111?from=12345&limit=200000", null, "XM+hsuSs6nuy/5eDRty1IjtVCAdr8xPFRAZ/b8RXDm8=")]
        [InlineData("GET with query params and separator in path", "GET", "/testapi/v1/configs/111;222;333?from=12345&limit=200000", null, "pmQF7Is2+O4r/mMojPR4yeF58BrempNNoBX5/DT0Fxs=")]
        public async Task SignAsync_MatchesOfficialVector(string testName, string method, string path, string body, string expectedSignature)
        {
            Assert.Equal(ExpectedPrefix + expectedSignature, await SignAsync(method, path, body));
        }

        [Theory]
        [InlineData("POST length equals max_body", 2048)]
        [InlineData("POST too large", 4096)]
        public async Task SignAsync_HashesOnlyTheFirstMaxBodyBytesOfAPost(string testName, int bodyLength)
        {
            // both official cases expect the same signature: the body is truncated to max_body before hashing
            Assert.Equal(ExpectedPrefix + "6Q6PiTipLae6n4GsSIDTCJ54bEbHUBp+4MUXrbQCBoY=", await SignAsync("POST", "/testapi/v1/t3", new string('d', bodyLength)));
        }
    }
}
