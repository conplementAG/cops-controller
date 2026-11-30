using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace ConplementAG.CopsController.Services
{
    /// <summary>
    /// Helpers for the sourceRange list of a Traefik ipAllowList middleware.
    /// </summary>
    public static class SourceRanges
    {
        private static readonly string[] Empty = Array.Empty<string>();

        /// <summary>
        /// Merges all given ranges into one deterministic list: trimmed, without empty entries, deduplicated
        /// (case-insensitive, IPv6 may be written in either case) and sorted ordinally.
        /// </summary>
        public static string[] Union(params IEnumerable<string>[] ranges)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var range in ranges ?? Array.Empty<IEnumerable<string>>())
            {
                if (range == null)
                {
                    continue;
                }

                foreach (var entry in range)
                {
                    var trimmed = entry?.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        set.Add(trimmed);
                    }
                }
            }

            var result = set.ToArray();
            Array.Sort(result, StringComparer.Ordinal);
            return result;
        }

        public static bool SequenceEqual(string[] first, string[] second)
        {
            return (first ?? Empty).SequenceEqual(second ?? Empty, StringComparer.Ordinal);
        }

        /// <summary>Returns the entries which are neither an IP address nor a CIDR range, sorted ordinally.</summary>
        public static string[] FindInvalid(IEnumerable<string> ranges)
        {
            if (ranges == null)
            {
                return Empty;
            }

            var invalid = ranges
                .Where(entry => !IsValidSourceRange(entry))
                .Select(entry => entry?.Trim() ?? "<null>")
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            Array.Sort(invalid, StringComparer.Ordinal);
            return invalid;
        }

        /// <summary>
        /// Accepts what Traefik accepts (Go net.ParseIP / net.ParseCIDR): a bare IPv4/IPv6 address or a CIDR range. The
        /// address of a range may have host bits set (Akamai publishes e.g. 192.0.2.114/24), so System.Net.IPNetwork is
        /// deliberately not used. System.Net.IPAddress alone is too lenient: it also parses shortened (10/8), hex and
        /// octal (0x7f.0.0.1, 010.0.0.1) IPv4 octets, bracketed IPv6 ([::1]) and zone ids (fe80::1%eth0), all of which
        /// Traefik rejects, and an unparsable sourceRange disables every router using the middleware.
        /// </summary>
        public static bool IsValidSourceRange(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var trimmed = value.Trim();
            var slash = trimmed.IndexOf('/');
            var addressPart = slash < 0 ? trimmed : trimmed.Substring(0, slash);
            var isIPv6 = addressPart.IndexOf(':') >= 0;

            if (isIPv6 ? !IsStrictIPv6(addressPart) : !IsStrictIPv4(addressPart))
            {
                return false;
            }

            if (slash < 0)
            {
                return true;
            }

            var prefixPart = trimmed.Substring(slash + 1);
            if (!IsDecimalWithoutLeadingZeros(prefixPart) || !int.TryParse(prefixPart, NumberStyles.None, CultureInfo.InvariantCulture, out var prefixLength))
            {
                return false;
            }

            return prefixLength <= (isIPv6 ? 128 : 32);
        }

        /// <summary>Exactly four decimal octets of up to three digits without leading zeros, each at most 255.</summary>
        private static bool IsStrictIPv4(string address)
        {
            var octets = address.Split('.');
            if (octets.Length != 4)
            {
                return false;
            }

            foreach (var octet in octets)
            {
                if (!IsDecimalWithoutLeadingZeros(octet) || octet.Length > 3 || int.Parse(octet, CultureInfo.InvariantCulture) > 255)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Hex groups and colons only (optionally with an embedded strict IPv4 address), no brackets, no zone id.</summary>
        private static bool IsStrictIPv6(string address)
        {
            foreach (var c in address)
            {
                if (!(c == ':' || c == '.' || Uri.IsHexDigit(c)))
                {
                    return false;
                }
            }

            if (address.IndexOf('.') >= 0 && !IsStrictIPv4(address.Substring(address.LastIndexOf(':') + 1)))
            {
                return false;
            }

            return IPAddress.TryParse(address, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetworkV6;
        }

        private static bool IsDecimalWithoutLeadingZeros(string digits)
        {
            if (digits.Length == 0 || digits.Any(c => c < '0' || c > '9'))
            {
                return false;
            }

            return digits.Length == 1 || digits[0] != '0';
        }
    }
}
