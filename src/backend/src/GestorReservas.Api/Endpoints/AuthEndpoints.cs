using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Auth;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/login", async (LoginRequest request, AuthService service, CancellationToken ct) =>
        {
            var (result, error) = await service.LoginAsync(request, ct);
            return result is not null ? Results.Ok(result) : Problem(error!.Value);
        }).AllowAnonymous();

        auth.MapPost("/refresh", async (RefreshRequest request, AuthService service, CancellationToken ct) =>
        {
            var (result, error) = await service.RefreshAsync(request, ct);
            return result is not null ? Results.Ok(result) : Problem(error!.Value);
        }).AllowAnonymous();

        app.MapGet("/api/me", async (ICurrentUser current, IAppDbContext db, AuthService service, CancellationToken ct) =>
        {
            var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == current.UserId, ct);
            if (user is null)
                return Results.Unauthorized();
            var permissions = await service.GetEffectivePermissionsAsync(user, ct);
            return Results.Ok(new UserProfile(user.UserId, user.Email, user.FirstName, user.LastName, user.Role?.Code ?? "",
                user.CompanyId, user.BranchId, await service.GetCompanyTypeAsync(user, ct), permissions.OrderBy(p => p).ToList()));
        }).RequireAuthorization().WithTags("Auth");
    }

    private static IResult Problem(AuthError error) => error switch
    {
        AuthError.LockedOut => Results.Problem("Account is locked. Try again later.", statusCode: StatusCodes.Status423Locked, title: "locked_out"),
        AuthError.Inactive => Results.Problem("User is not active.", statusCode: StatusCodes.Status403Forbidden, title: "inactive"),
        AuthError.InvalidToken => Results.Problem("Invalid or expired token.", statusCode: StatusCodes.Status401Unauthorized, title: "invalid_token"),
        _ => Results.Problem("Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized, title: "invalid_credentials"),
    };
}
