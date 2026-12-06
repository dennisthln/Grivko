using Workshop.Api.Application.TimeClock;
using Xunit;

namespace Workshop.Api.Tests;

public sealed class FirmwareVersionTests
{
    [Fact]
    public void Card_uid_normalization_is_case_and_separator_insensitive()
    {
        Assert.Equal(CardKeyNormalization.Hash("04A37F91"), CardKeyNormalization.Hash("04:a3-7f 91"));
    }

    [Fact]
    public void Malformed_card_uid_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => CardKeyNormalization.Normalize("not-a-card"));
    }

    [Fact]
    public void Semantic_versions_are_not_compared_lexicographically()
    {
        Assert.True(FirmwareVersion.TryParse("1.0.10", out var newer));
        Assert.True(FirmwareVersion.TryParse("1.0.9", out var older));
        Assert.True(newer!.CompareTo(older) > 0);
    }

    [Fact]
    public void Stable_release_is_newer_than_its_prerelease()
    {
        Assert.True(FirmwareVersion.TryParse("1.2.0", out var stable));
        Assert.True(FirmwareVersion.TryParse("1.2.0-rc.1", out var candidate));
        Assert.True(stable!.CompareTo(candidate) > 0);
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("latest")]
    [InlineData("1.0.0-")]
    public void Invalid_versions_are_rejected(string value)
    {
        Assert.False(FirmwareVersion.TryParse(value, out _));
    }
}
