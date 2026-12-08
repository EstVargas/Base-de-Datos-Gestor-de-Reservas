using GestorReservas.Domain.Entities;

namespace GestorReservas.Application.Auth;

public interface IPasswordHasher
{
    string Hash(User user, string password);
    PasswordCheck Verify(User user, string hash, string password);
}

public enum PasswordCheck { Failed, Success, SuccessRehashNeeded }

public sealed record TokenSubject(
    Guid UserId,
    Guid? CompanyId,
    Guid? BranchId,
    string RoleCode,
    string Email,
    IReadOnlyCollection<string> Permissions,
    long PasswordStamp);

public sealed record TokenPair(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt);

public sealed record RefreshTokenData(Guid UserId, long PasswordStamp);

public interface ITokenService
{
    TokenPair Issue(TokenSubject subject);
    Task<RefreshTokenData?> ReadRefreshTokenAsync(string refreshToken);
}

public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);

public sealed record AuthResult(TokenPair Tokens, UserProfile User);

public sealed record UserProfile(
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string Role,
    Guid? CompanyId,
    Guid? BranchId,
    string? CompanyType,
    IReadOnlyCollection<string> Permissions);

public enum AuthError { InvalidCredentials, LockedOut, Inactive, InvalidToken }
