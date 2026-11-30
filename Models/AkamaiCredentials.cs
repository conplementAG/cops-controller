using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ConplementAG.CopsController.Services;

namespace ConplementAG.CopsController.Models
{
    /// <summary>
    /// Akamai EdgeGrid API client credentials, read from a Kubernetes secret. Two layouts are supported and may be
    /// mixed: the four separate keys host, client_token, client_secret and access_token, or one key "edgerc" holding
    /// an .edgerc file whose [default] section provides the values. Separate keys win over the edgerc content.
    /// </summary>
    public sealed class AkamaiCredentials
    {
        public const string HostKey = "host";
        public const string ClientTokenKey = "client_token";
        public const string ClientSecretKey = "client_secret";
        public const string AccessTokenKey = "access_token";

        public const string EdgercKey = "edgerc";
        public const string EdgercSection = "default";

        public AkamaiCredentials(string host, string clientToken, string clientSecret, string accessToken)
        {
            Host = host ?? throw new ArgumentNullException(nameof(host));
            ClientToken = clientToken ?? throw new ArgumentNullException(nameof(clientToken));
            ClientSecret = clientSecret ?? throw new ArgumentNullException(nameof(clientSecret));
            AccessToken = accessToken ?? throw new ArgumentNullException(nameof(accessToken));
        }

        /// <summary>Akamai API host without scheme, e.g. akab-xxxx.luna.akamaiapis.net</summary>
        public string Host { get; }

        public string ClientToken { get; }

        public string ClientSecret { get; }

        public string AccessToken { get; }

        /// <summary>
        /// Creates credentials from the data of a Kubernetes secret (values are already base64 decoded).
        /// Values are trimmed (kubectl --from-file leaves a trailing newline) and the host is normalized.
        /// </summary>
        public static AkamaiCredentials FromSecretData(IDictionary<string, byte[]> data, string secretNamespace, string secretName)
        {
            data ??= new Dictionary<string, byte[]>();
            var missing = new List<string>();

            var edgerc = data.TryGetValue(EdgercKey, out var edgercBytes) && edgercBytes != null
                ? ParseEdgerc(Encoding.UTF8.GetString(edgercBytes), EdgercSection)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string Read(string key)
            {
                if (data.TryGetValue(key, out var bytes) && bytes != null)
                {
                    var value = Encoding.UTF8.GetString(bytes).Trim();
                    if (value.Length > 0)
                    {
                        return value;
                    }
                }

                if (edgerc.TryGetValue(key, out var edgercValue) && !string.IsNullOrWhiteSpace(edgercValue))
                {
                    return edgercValue.Trim();
                }

                missing.Add(key);
                return null;
            }

            var host = Read(HostKey);
            var clientToken = Read(ClientTokenKey);
            var clientSecret = Read(ClientSecretKey);
            var accessToken = Read(AccessTokenKey);

            if (missing.Count > 0)
            {
                missing.Sort(StringComparer.Ordinal);
                throw new AkamaiCredentialsException(
                    $"Credentials secret {secretNamespace}/{secretName} is missing key(s): {string.Join(", ", missing)} " +
                    $"(expected as separate keys or in the [{EdgercSection}] section of the key {EdgercKey})");
            }

            return new AkamaiCredentials(NormalizeHost(host), clientToken, clientSecret, accessToken);
        }

        /// <summary>
        /// Minimal parser for the .edgerc INI format: "key = value" lines below "[section]" headers, comments start
        /// with # or ;. Returns the values of the requested section; if that section does not exist but the file
        /// contains exactly one section (or no header at all), that one is used.
        /// </summary>
        public static Dictionary<string, string> ParseEdgerc(string content, string section)
        {
            var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var current = string.Empty;

            foreach (var rawLine in (content ?? string.Empty).Split('\n'))
            {
                var line = rawLine.Trim();

                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    current = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                var separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = line.Substring(0, separator).Trim();
                var value = line.Substring(separator + 1).Trim();

                if (value.Length >= 2 && (value[0] == '"' && value[value.Length - 1] == '"' || value[0] == '\'' && value[value.Length - 1] == '\''))
                {
                    value = value.Substring(1, value.Length - 2);
                }

                if (!sections.TryGetValue(current, out var values))
                {
                    values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    sections[current] = values;
                }

                values[key] = value;
            }

            if (sections.TryGetValue(section ?? string.Empty, out var requested))
            {
                return requested;
            }

            return sections.Count == 1 ? sections.Values.First() : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Strips an optional scheme and trailing slashes; EdgeGrid signs the bare host name.</summary>
        public static string NormalizeHost(string host)
        {
            var value = host?.Trim() ?? string.Empty;

            foreach (var scheme in new[] { "https://", "http://" })
            {
                if (value.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                {
                    value = value.Substring(scheme.Length);
                    break;
                }
            }

            return value.TrimEnd('/');
        }

        // never expose the secret parts, e.g. through structured logging of this object
        public override string ToString() => $"AkamaiCredentials(host={Host})";
    }
}
