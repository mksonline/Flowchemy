using Flowchemy.Web.Client.Api;
using Flowchemy.Web.Hosting;

namespace Flowchemy.Web.Tests.Hosting;

/// <summary>Reading stored preferences (DEC-028): a document the app can't use gives the defaults instead of an error.</summary>
public sealed class UserPreferencesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"theme\":\"dark\",\"projectView\":\"list\",\"projectPageSize\":7}")]
    [InlineData("{\"theme\":3,\"projectView\":\"list\",\"projectPageSize\":12}")]
    public void Read_UnusableDocument_GivesTheDefaults(string? json)
    {
        Assert.Equal(PreferencesDto.Default, UserPreferences.Read(json));
    }

    [Fact]
    public void Read_StoredDocument_GivesItsValues()
    {
        Assert.Equal(
            new PreferencesDto(ThemeMode.Dark, ProjectView.List, 12),
            UserPreferences.Read("{\"theme\":\"dark\",\"projectView\":\"list\",\"projectPageSize\":12}"));
    }

    [Fact]
    public void Problems_Defaults_AreNone()
    {
        Assert.Empty(UserPreferences.Problems(PreferencesDto.Default));
    }

    [Fact]
    public void Problems_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => UserPreferences.Problems(null!));
    }
}
