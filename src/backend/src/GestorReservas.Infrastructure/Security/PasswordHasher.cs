using GestorReservas.Application.Auth;
using GestorReservas.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace GestorReservas.Infrastructure.Security;

/// <summary>PBKDF2 de ASP.NET Core Identity (licencia MIT). El hash incluye su versión, así que puede mejorarse sin romper contraseñas viejas.</summary>
public sealed class PasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _inner = new();

    public string Hash(User user, string password) => _inner.HashPassword(user, password);

    public PasswordCheck Verify(User user, string hash, string password)
    {
        if (string.IsNullOrEmpty(hash))
            return PasswordCheck.Failed;
        try
        {
            return _inner.VerifyHashedPassword(user, hash, password) switch
            {
                PasswordVerificationResult.Success => PasswordCheck.Success,
                PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
                _ => PasswordCheck.Failed,
            };
        }
        catch (FormatException)
        {
            // Hash con otro formato (por ejemplo, cargado a mano en la base).
            return PasswordCheck.Failed;
        }
    }
}
