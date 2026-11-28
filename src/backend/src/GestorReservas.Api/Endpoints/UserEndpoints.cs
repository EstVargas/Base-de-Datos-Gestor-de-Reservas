using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Common;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users").WithTags("Users");
        users.MapGet("/", (Guid? companyId, string? search, int? page, int? pageSize, UserService s, CancellationToken ct) =>
            s.ListAsync(companyId, search, new PageQuery(page ?? 1, pageSize ?? 50), ct)).RequirePermission(Permissions.UserView);
        users.MapGet("/{id:guid}", (Guid id, UserService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.UserView);
        users.MapPost("/", async (CreateUserRequest r, UserService s, CancellationToken ct) =>
        {
            var u = await s.CreateAsync(r, ct);
            return Results.Created($"/api/users/{u.UserId}", u);
        }).RequirePermission(Permissions.UserCreate);
        users.MapPut("/{id:guid}", (Guid id, UpdateUserRequest r, UserService s, CancellationToken ct) =>
            s.UpdateAsync(id, r, ct)).RequirePermission(Permissions.UserUpdate);
        users.MapPut("/{id:guid}/role", (Guid id, AssignRoleRequest r, UserService s, CancellationToken ct) =>
            s.AssignRoleAsync(id, r, ct)).RequirePermission(Permissions.UserAssignRole);
        users.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, UserService s, CancellationToken ct) =>
            s.SetStatusAsync(id, r, ct)).RequirePermission(Permissions.UserDisable);
        users.MapPost("/{id:guid}/reset-password", async (Guid id, ResetPasswordRequest r, UserService s, CancellationToken ct) =>
        {
            await s.ResetPasswordAsync(id, r, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.UserResetPassword);

        users.MapGet("/{id:guid}/permissions", (Guid id, UserService s, CancellationToken ct) =>
            s.GetPermissionsAsync(id, ct)).RequirePermission(Permissions.PermissionView);
        users.MapPut("/{id:guid}/permissions/{code}", (Guid id, string code, PermissionExceptionRequest r, UserService s, CancellationToken ct) =>
            s.SetPermissionAsync(id, code, r, ct)).RequirePermission(Permissions.PermissionAssign);
        users.MapDelete("/{id:guid}/permissions/{code}", (Guid id, string code, UserService s, CancellationToken ct) =>
            s.RevokePermissionAsync(id, code, ct)).RequirePermission(Permissions.PermissionAssign);

        app.MapPost("/api/me/password", async (ChangePasswordRequest r, UserService s, CancellationToken ct) =>
        {
            await s.ChangeOwnPasswordAsync(r, ct);
            return Results.NoContent();
        }).RequireAuthorization().WithTags("Auth");
    }
}
