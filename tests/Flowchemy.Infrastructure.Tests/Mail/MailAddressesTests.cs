using Flowchemy.Infrastructure.Mail;

namespace Flowchemy.Infrastructure.Tests.Mail;

/// <summary>Only bare addresses are accepted, so typed text can't reach a mail header (DEC-036).</summary>
public sealed class MailAddressesTests
{
    [Theory]
    [InlineData("ada@flowchemy.test", "ada@flowchemy.test")]
    [InlineData("  ada@flowchemy.test ", "ada@flowchemy.test")]
    public void TryNormalize_BareAddress_ReturnsItTrimmed(string input, string expected)
    {
        Assert.True(MailAddresses.TryNormalize(input, out var address));
        Assert.Equal(expected, address);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("\"Anyone\" <ada@flowchemy.test>")]
    [InlineData("Ada <ada@flowchemy.test>")]
    public void TryNormalize_NotABareAddress_IsRefused(string? input)
    {
        Assert.False(MailAddresses.TryNormalize(input, out var address));
        Assert.Null(address);
    }

    [Fact]
    public void TryNormalize_TooLong_IsRefused() =>
        Assert.False(MailAddresses.TryNormalize(new string('a', MailAddresses.MaxLength - 11) + "@example.com", out _));
}
