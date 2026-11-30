using ConplementAG.CopsController.Services;
using Xunit;

namespace ConplementAG.CopsController.Tests
{
    public class SourceRangesTests
    {
        [Fact]
        public void Union_MergesTrimsDeduplicatesAndSorts()
        {
            var result = SourceRanges.Union(
                new[] { " 23.0.0.0/12", "2001:DB8::/32" },
                new[] { "23.0.0.0/12", "10.0.0.0/8", "", null },
                null,
                new[] { "2001:db8::/32" });

            Assert.Equal(new[] { "10.0.0.0/8", "2001:DB8::/32", "23.0.0.0/12" }, result);
        }

        [Fact]
        public void Union_IsDeterministicRegardlessOfInputOrder()
        {
            var first = SourceRanges.Union(new[] { "b/32", "a/32" }, new[] { "c/32" });
            var second = SourceRanges.Union(new[] { "c/32" }, new[] { "a/32", "b/32" });

            Assert.Equal(first, second);
        }

        [Fact]
        public void Union_WithoutInput_IsEmpty()
        {
            Assert.Empty(SourceRanges.Union());
            Assert.Empty(SourceRanges.Union(null, new string[0]));
        }

        [Fact]
        public void SequenceEqual_IsNullSafeAndOrdinal()
        {
            Assert.True(SourceRanges.SequenceEqual(null, null));
            Assert.True(SourceRanges.SequenceEqual(null, new string[0]));
            Assert.True(SourceRanges.SequenceEqual(new[] { "a", "b" }, new[] { "a", "b" }));
            Assert.False(SourceRanges.SequenceEqual(new[] { "a", "b" }, new[] { "b", "a" }));
            Assert.False(SourceRanges.SequenceEqual(new[] { "a" }, new[] { "A" }));
            Assert.False(SourceRanges.SequenceEqual(new[] { "a" }, null));
        }

        [Theory]
        [InlineData("10.0.0.0/8")]
        [InlineData("192.0.2.114/24")]
        [InlineData("192.0.2.10")]
        [InlineData("0.0.0.0/0")]
        [InlineData("255.255.255.255/32")]
        [InlineData("2001:db8::/32")]
        [InlineData("2001:DB8::/32")]
        [InlineData("2001:db8::1")]
        [InlineData("::/0")]
        [InlineData("::ffff:192.0.2.10")]
        [InlineData(" 10.0.0.0/8 ")]
        public void IsValidSourceRange_AcceptsAddressesAndRanges(string value)
        {
            Assert.True(SourceRanges.IsValidSourceRange(value));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("abc")]
        [InlineData("10.0.0.0/33")]
        [InlineData("10.0.0.0/-1")]
        [InlineData("10.0.0.0/")]
        [InlineData("10.0.0.0/8/8")]
        [InlineData("10/8")]
        [InlineData("192.168.1/24")]
        [InlineData("2001:db8::/129")]
        public void IsValidSourceRange_RejectsInvalidEntries(string value)
        {
            Assert.False(SourceRanges.IsValidSourceRange(value));
        }

        /// <summary>
        /// System.Net.IPAddress parses these, Traefik (Go net.ParseIP / net.ParseCIDR) does not; an entry Traefik cannot
        /// parse disables every router using the middleware, so they must be reported as invalid spec instead.
        /// </summary>
        [Theory]
        [InlineData("0x7f.0.0.1")]
        [InlineData("010.0.0.1/8")]
        [InlineData("1.2.3.04")]
        [InlineData("256.0.0.1")]
        [InlineData("1.2.3.4.5")]
        [InlineData("10.0.0.0/08")]
        [InlineData("10.0.0.0/+8")]
        [InlineData("[::1]")]
        [InlineData("[2001:db8::]/32")]
        [InlineData("fe80::1%eth0")]
        [InlineData("::ffff:010.0.0.1")]
        [InlineData("2001:db8::zzzz")]
        public void IsValidSourceRange_RejectsWhatTraefikRejects(string value)
        {
            Assert.False(SourceRanges.IsValidSourceRange(value));
        }

        [Fact]
        public void FindInvalid_ReturnsSortedDistinctInvalidEntries()
        {
            var invalid = SourceRanges.FindInvalid(new[] { "10.0.0.0/8", "zzz", "abc", "zzz", null, "2001:db8::/32" });

            Assert.Equal(new[] { "<null>", "abc", "zzz" }, invalid);
        }

        [Fact]
        public void FindInvalid_WithoutInput_IsEmpty()
        {
            Assert.Empty(SourceRanges.FindInvalid(null));
            Assert.Empty(SourceRanges.FindInvalid(new string[0]));
        }
    }
}
