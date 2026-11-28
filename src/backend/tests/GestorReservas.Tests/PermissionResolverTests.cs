using GestorReservas.Application.Auth;

namespace GestorReservas.Tests;

public sealed class PermissionResolverTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Role_permissions_are_kept()
    {
        var result = PermissionResolver.Resolve(["tour.view", "tour.create"], [], Now);
        Assert.Equal(["tour.create", "tour.view"], result.Order());
    }

    [Fact]
    public void A_grant_adds_a_permission()
    {
        var result = PermissionResolver.Resolve(["tour.view"], [new("audit.view", true, null, null)], Now);
        Assert.Contains("audit.view", result);
    }

    [Fact]
    public void An_explicit_deny_wins_over_the_role()
    {
        var result = PermissionResolver.Resolve(["tour.view", "tour.create"], [new("tour.create", false, null, null)], Now);
        Assert.DoesNotContain("tour.create", result);
    }

    [Fact]
    public void A_deny_wins_even_over_a_grant_of_the_same_permission()
    {
        var result = PermissionResolver.Resolve([], [new("audit.view", true, null, null), new("audit.view", false, null, null)], Now);
        Assert.DoesNotContain("audit.view", result);
    }

    [Fact]
    public void Expired_or_revoked_exceptions_are_ignored()
    {
        var result = PermissionResolver.Resolve(["tour.view"],
        [
            new("tour.view", false, Now.AddMinutes(-1), null),
            new("audit.view", true, null, Now.AddDays(-1)),
        ], Now);
        Assert.Contains("tour.view", result);
        Assert.DoesNotContain("audit.view", result);
    }
}
