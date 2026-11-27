using ACCloud.DocumentStudio.Application.Accounts;
using ACCloud.DocumentStudio.Domain.Entities;
using ACCloud.DocumentStudio.UnitTests.Fakes;

namespace ACCloud.DocumentStudio.UnitTests;

public class AccountTests
{
    [Fact]
    public void Generated_Keys_Have_Expected_Format_And_Are_Unique()
    {
        var (key, prefix, hash) = ApiKeyFormat.Generate();
        var (other, otherPrefix, _) = ApiKeyFormat.Generate();

        Assert.StartsWith($"dsk_{prefix}_", key);
        Assert.Equal(60, key.Length);
        Assert.Equal(prefix, ApiKeyFormat.TryGetPrefix(key));
        Assert.Equal(hash, ApiKeyFormat.Hash(key));
        Assert.Equal(32, hash.Length);
        Assert.NotEqual(key, other);
        Assert.NotEqual(prefix, otherPrefix);
        Assert.Equal($"dsk_{prefix}_…", ApiKeyFormat.Display(prefix));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dsk_corta")]
    [InlineData("abc_aaaaaaaaaaaa_0123456789012345678901234567890123456789012")]
    [InlineData("dsk_aaaaaaaaaaaa-0123456789012345678901234567890123456789012")]
    public void Malformed_Keys_Have_No_Prefix(string? key)
    {
        Assert.Null(ApiKeyFormat.TryGetPrefix(key));
    }

    [Fact]
    public void Last_Used_Is_Written_At_Most_Every_Five_Minutes()
    {
        var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        var (_, prefix, hash) = ApiKeyFormat.Generate();
        var key = ApiKey.Create(Guid.NewGuid(), "k", prefix, hash, now);

        Assert.True(key.Touch(now));
        Assert.False(key.Touch(now.AddMinutes(4)));
        Assert.True(key.Touch(now.AddMinutes(5)));
    }

    [Fact]
    public void Workspace_Context_Cannot_Be_Switched()
    {
        var context = TestAccounts.Context();

        Assert.Throws<InvalidOperationException>(() => context.Set(Guid.NewGuid(), null));
    }

    [Fact]
    public void Revoked_Key_Stays_Revoked_At_First_Date()
    {
        var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        var (_, prefix, hash) = ApiKeyFormat.Generate();
        var key = ApiKey.Create(Guid.NewGuid(), "k", prefix, hash, now);

        key.Revoke(now);
        key.Revoke(now.AddDays(1));

        Assert.Equal(now, key.RevokedAt);
    }
}
