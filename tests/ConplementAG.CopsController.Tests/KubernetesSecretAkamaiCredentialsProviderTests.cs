using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConplementAG.CopsController.Services;
using k8s.Autorest;
using k8s.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class KubernetesSecretAkamaiCredentialsProviderTests
    {
        private sealed class FakeSecretReader : IKubernetesSecretReader
        {
            public string RequestedName { get; private set; }
            public string RequestedNamespace { get; private set; }
            public Func<CancellationToken, Task<V1Secret>> Result { get; set; }

            public Task<V1Secret> ReadAsync(string name, string @namespace, CancellationToken cancellationToken)
            {
                RequestedName = name;
                RequestedNamespace = @namespace;
                return Result(cancellationToken);
            }
        }

        private static HttpOperationException ApiError(HttpStatusCode statusCode)
        {
            return new HttpOperationException("api error") { Response = new HttpResponseMessageWrapper(new HttpResponseMessage(statusCode), "") };
        }

        /// <summary>A read which never completes on its own, like a hanging API server.</summary>
        private static async Task<V1Secret> HangingRead(CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return null;
        }

        private static KubernetesSecretAkamaiCredentialsProvider Provider(FakeSecretReader reader, int requestTimeoutSeconds = 20)
        {
            return new KubernetesSecretAkamaiCredentialsProvider(reader, Options.Create(new SiteShieldOptions { CredentialsSecretName = "akamai-siteshield-credentials", RequestTimeoutSeconds = requestTimeoutSeconds }));
        }

        [Fact]
        public async Task GetCredentialsAsync_ReadsConfiguredSecretFromGivenNamespace()
        {
            var reader = new FakeSecretReader
            {
                Result = _ => Task.FromResult(new V1Secret
                {
                    Data = new Dictionary<string, byte[]>
                    {
                        ["host"] = Encoding.UTF8.GetBytes("akab-x.luna.akamaiapis.net"),
                        ["client_token"] = Encoding.UTF8.GetBytes("ct"),
                        ["client_secret"] = Encoding.UTF8.GetBytes("cs"),
                        ["access_token"] = Encoding.UTF8.GetBytes("at")
                    }
                })
            };

            var credentials = await Provider(reader).GetCredentialsAsync("myapp", CancellationToken.None);

            Assert.Equal("akamai-siteshield-credentials", reader.RequestedName);
            Assert.Equal("myapp", reader.RequestedNamespace);
            Assert.Equal("akab-x.luna.akamaiapis.net", credentials.Host);
            Assert.Equal("ct", credentials.ClientToken);
        }

        [Fact]
        public async Task GetCredentialsAsync_SecretNotFound_ReportsStableMessage()
        {
            var reader = new FakeSecretReader { Result = _ => throw ApiError(HttpStatusCode.NotFound) };

            var ex = await Assert.ThrowsAsync<AkamaiCredentialsException>(() => Provider(reader).GetCredentialsAsync("myapp", CancellationToken.None));

            Assert.StartsWith("Credentials secret myapp/akamai-siteshield-credentials not found", ex.Message);
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden, 403)]
        [InlineData(HttpStatusCode.Unauthorized, 401)]
        public async Task GetCredentialsAsync_AccessDenied_ReportsRbacHint(HttpStatusCode statusCode, int code)
        {
            var reader = new FakeSecretReader { Result = _ => throw ApiError(statusCode) };

            var ex = await Assert.ThrowsAsync<AkamaiCredentialsException>(() => Provider(reader).GetCredentialsAsync("myapp", CancellationToken.None));

            Assert.Contains($"denied (HTTP {code})", ex.Message);
            Assert.Contains("ClusterRole", ex.Message);
        }

        [Fact]
        public async Task GetCredentialsAsync_OtherApiError_ReportsStatusCode()
        {
            var reader = new FakeSecretReader { Result = _ => throw ApiError(HttpStatusCode.InternalServerError) };

            var ex = await Assert.ThrowsAsync<AkamaiCredentialsException>(() => Provider(reader).GetCredentialsAsync("myapp", CancellationToken.None));

            Assert.Equal("Reading credentials secret myapp/akamai-siteshield-credentials failed (HTTP 500)", ex.Message);
        }

        [Fact]
        public async Task GetCredentialsAsync_SecretReadTimesOut_ReportsTimeout()
        {
            var reader = new FakeSecretReader { Result = HangingRead };

            var ex = await Assert.ThrowsAsync<AkamaiCredentialsException>(() => Provider(reader, requestTimeoutSeconds: 1).GetCredentialsAsync("myapp", CancellationToken.None));

            Assert.Equal("Reading credentials secret myapp/akamai-siteshield-credentials timed out after 1s", ex.Message);
            Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);
        }

        [Fact]
        public async Task GetCredentialsAsync_HookCancelled_PropagatesCancellation()
        {
            var reader = new FakeSecretReader { Result = HangingRead };
            using var hook = new CancellationTokenSource();
            hook.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Provider(reader).GetCredentialsAsync("myapp", hook.Token));
        }

        [Fact]
        public async Task GetCredentialsAsync_SecretWithoutData_ReportsMissingKeys()
        {
            var reader = new FakeSecretReader { Result = _ => Task.FromResult(new V1Secret()) };

            var ex = await Assert.ThrowsAsync<AkamaiCredentialsException>(() => Provider(reader).GetCredentialsAsync("myapp", CancellationToken.None));

            Assert.Contains("is missing key(s)", ex.Message);
        }

        [Fact]
        public async Task GetCredentialsAsync_RequiresNamespace()
        {
            await Assert.ThrowsAsync<ArgumentException>(() => Provider(new FakeSecretReader()).GetCredentialsAsync("", CancellationToken.None));
        }
    }
}
