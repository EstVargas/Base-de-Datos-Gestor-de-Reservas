namespace GestorReservas.Application.Common;

/// <summary>Error de negocio que la API convierte en una respuesta ProblemDetails.</summary>
public abstract class AppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public abstract int StatusCode { get; }
}

/// <summary>404: no existe o la empresa del usuario no lo puede ver.</summary>
public sealed class NotFoundException(string entity)
    : AppException("not_found", $"{entity} not found.")
{
    public override int StatusCode => 404;
}

/// <summary>403: tiene sesión, pero no le corresponde esta acción.</summary>
public sealed class ForbiddenException(string message)
    : AppException("forbidden", message)
{
    public override int StatusCode => 403;
}

/// <summary>400: datos inválidos, por campo.</summary>
public sealed class ValidationException(IDictionary<string, string[]> errors)
    : AppException("validation", "One or more fields are invalid.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
    public override int StatusCode => 400;
}

/// <summary>409: choca con datos existentes (código repetido, sin cupo...).</summary>
public sealed class ConflictException(string code, string message)
    : AppException(code, message)
{
    public override int StatusCode => 409;
}

/// <summary>422: los datos son válidos pero una regla de negocio lo impide.</summary>
public sealed class BusinessRuleException(string code, string message)
    : AppException(code, message)
{
    public override int StatusCode => 422;
}

/// <summary>Junta errores de validación por campo y los lanza juntos.</summary>
public sealed class Validator
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public Validator Check(bool ok, string field, string message)
    {
        if (!ok)
        {
            if (!_errors.TryGetValue(field, out var list))
                _errors[field] = list = [];
            list.Add(message);
        }
        return this;
    }

    public Validator Required(string? value, string field, int maxLength = int.MaxValue) =>
        Check(!string.IsNullOrWhiteSpace(value), field, "Required.")
            .Check(value is null || value.Length <= maxLength, field, $"At most {maxLength} characters.");

    public Validator MaxLength(string? value, string field, int maxLength) =>
        Check(value is null || value.Length <= maxLength, field, $"At most {maxLength} characters.");

    public Validator Currency(string? value, string field) =>
        Check(value is { Length: 3 } && value.All(char.IsAsciiLetterUpper), field, "Use a 3-letter ISO 4217 code, like USD.");

    public Validator Country(string? value, string field) =>
        Check(value is { Length: 2 } && value.All(char.IsAsciiLetterUpper), field, "Use a 2-letter ISO 3166 code, like CR.");

    public Validator Email(string? value, string field, bool required = false) =>
        Check(required ? !string.IsNullOrWhiteSpace(value) : true, field, "Required.")
            .Check(string.IsNullOrWhiteSpace(value) || (value.Contains('@') && value.Length <= 255), field, "Invalid email.");

    public void ThrowIfInvalid()
    {
        if (_errors.Count > 0)
            throw new ValidationException(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
    }
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record PageQuery(int Page = 1, int PageSize = 50)
{
    public int SafePage => Math.Max(1, Page);
    public int SafeSize => Math.Clamp(PageSize, 1, 200);
    public int Skip => (SafePage - 1) * SafeSize;
}

public sealed record StatusRequest(string Status, string? Reason = null);
