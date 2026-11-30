using System.Collections.Generic;
using System.Text;
using ConplementAG.CopsController.Models;
using ConplementAG.CopsController.Services;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class AkamaiCredentialsTests
    {
        private static Dictionary<string, byte[]> Data(string host = "akab-x.luna.akamaiapis.net", string clientToken = "ct", string clientSecret = "cs", string accessToken = "at")
        {
            var data = new Dictionary<string, byte[]>();

            void Add(string key, string value)
            {
                if (value != null)
                {
                    data[key] = Encoding.UTF8.GetBytes(value);
                }
            }

            Add("host", host);
            Add("client_token", clientToken);
            Add("client_secret", clientSecret);
            Add("access_token", accessToken);
            return data;
        }

        [Fact]
        public void FromSecretData_TrimsValuesAndNormalizesHost()
        {
            var credentials = AkamaiCredentials.FromSecretData(Data(host: "https://akab-x.luna.akamaiapis.net/\n", clientToken: "ct\n"), "myapp", "akamai-siteshield-credentials");

            Assert.Equal("akab-x.luna.akamaiapis.net", credentials.Host);
            Assert.Equal("ct", credentials.ClientToken);
            Assert.Equal("cs", credentials.ClientSecret);
            Assert.Equal("at", credentials.AccessToken);
        }

        [Fact]
        public void FromSecretData_ReportsMissingAndEmptyKeysSorted()
        {
            var ex = Assert.Throws<AkamaiCredentialsException>(() => AkamaiCredentials.FromSecretData(Data(host: " ", accessToken: null), "myapp", "akamai-siteshield-credentials"));

            Assert.StartsWith("Credentials secret myapp/akamai-siteshield-credentials is missing key(s): access_token, host", ex.Message);
        }

        [Fact]
        public void FromSecretData_WithoutData_ReportsAllKeys()
        {
            var ex = Assert.Throws<AkamaiCredentialsException>(() => AkamaiCredentials.FromSecretData(null, "myapp", "akamai-siteshield-credentials"));

            Assert.StartsWith("Credentials secret myapp/akamai-siteshield-credentials is missing key(s): access_token, client_secret, client_token, host", ex.Message);
            Assert.Contains("[default] section of the key edgerc", ex.Message);
        }

        private const string Edgerc = "[default]\r\nclient_secret = C113nt53KR3TN6N90yVuAgICxIRwsObLi0E67/N8eRN=\r\nhost = akab-x.luna.akamaiapis.net\r\naccess_token = akab-access\r\nclient_token = akab-client\r\nmax-body = 131072\r\n";

        private static Dictionary<string, byte[]> EdgercData(string content) => new Dictionary<string, byte[]> { ["edgerc"] = Encoding.UTF8.GetBytes(content) };

        [Fact]
        public void FromSecretData_ReadsEdgercFormat()
        {
            var credentials = AkamaiCredentials.FromSecretData(EdgercData(Edgerc), "myapp", "akamai-siteshield-credentials");

            Assert.Equal("akab-x.luna.akamaiapis.net", credentials.Host);
            Assert.Equal("akab-client", credentials.ClientToken);
            Assert.Equal("C113nt53KR3TN6N90yVuAgICxIRwsObLi0E67/N8eRN=", credentials.ClientSecret);
            Assert.Equal("akab-access", credentials.AccessToken);
        }

        [Fact]
        public void FromSecretData_SeparateKeysWinOverEdgerc()
        {
            var data = EdgercData(Edgerc);
            data["host"] = Encoding.UTF8.GetBytes("https://other.luna.akamaiapis.net");

            var credentials = AkamaiCredentials.FromSecretData(data, "myapp", "akamai-siteshield-credentials");

            Assert.Equal("other.luna.akamaiapis.net", credentials.Host);
            Assert.Equal("akab-client", credentials.ClientToken);
        }

        [Fact]
        public void FromSecretData_EdgercWithoutDefaultSectionAmongSeveral_ReportsMissingKeys()
        {
            var content = "[papi]\nhost = a\nclient_token = b\nclient_secret = c\naccess_token = d\n[siteshield]\nhost = e\nclient_token = f\nclient_secret = g\naccess_token = h\n";

            var ex = Assert.Throws<AkamaiCredentialsException>(() => AkamaiCredentials.FromSecretData(EdgercData(content), "myapp", "akamai-siteshield-credentials"));

            Assert.Contains("missing key(s): access_token, client_secret, client_token, host", ex.Message);
        }

        [Fact]
        public void ParseEdgerc_UsesRequestedSectionAndIgnoresCommentsAndQuotes()
        {
            var content = "# comment\n; another comment\n\n[other]\nhost = other\n[default]\n  host = \"akab-x.luna.akamaiapis.net\"  \nclient_token='akab-client'\nbroken line without separator\nclient_secret = a=b==\n";

            var values = AkamaiCredentials.ParseEdgerc(content, "default");

            Assert.Equal("akab-x.luna.akamaiapis.net", values["host"]);
            Assert.Equal("akab-client", values["client_token"]);
            Assert.Equal("a=b==", values["client_secret"]);
            Assert.False(values.ContainsKey("access_token"));
        }

        [Fact]
        public void ParseEdgerc_FallsBackToTheOnlySectionOrToHeaderlessContent()
        {
            Assert.Equal("a", AkamaiCredentials.ParseEdgerc("[siteshield]\nhost = a\n", "default")["host"]);
            Assert.Equal("b", AkamaiCredentials.ParseEdgerc("host = b\n", "default")["host"]);
            Assert.Empty(AkamaiCredentials.ParseEdgerc("", "default"));
            Assert.Empty(AkamaiCredentials.ParseEdgerc(null, "default"));
        }

        [Theory]
        [InlineData("akab-x.luna.akamaiapis.net", "akab-x.luna.akamaiapis.net")]
        [InlineData("HTTPS://akab-x.luna.akamaiapis.net", "akab-x.luna.akamaiapis.net")]
        [InlineData("http://akab-x.luna.akamaiapis.net//", "akab-x.luna.akamaiapis.net")]
        [InlineData("  akab-x.luna.akamaiapis.net/ ", "akab-x.luna.akamaiapis.net")]
        [InlineData(null, "")]
        public void NormalizeHost_StripsSchemeAndSlashes(string input, string expected)
        {
            Assert.Equal(expected, AkamaiCredentials.NormalizeHost(input));
        }

        [Fact]
        public void ToString_DoesNotExposeSecrets()
        {
            var text = new AkamaiCredentials("host", "token-value", "secret-value", "access-value").ToString();

            Assert.Contains("host", text);
            Assert.DoesNotContain("secret-value", text);
            Assert.DoesNotContain("token-value", text);
            Assert.DoesNotContain("access-value", text);
        }
    }
}
