using GestorReservas.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GestorReservas.Api.Infrastructure;

/// <summary>Convierte los errores de negocio en respuestas ProblemDetails con un código estable en "title".</summary>
public sealed class AppExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails? details = exception switch
        {
            ValidationException v => new ValidationProblemDetails(v.Errors) { Title = v.Code, Detail = v.Message, Status = v.StatusCode },
            AppException a => new ProblemDetails { Title = a.Code, Detail = a.Message, Status = a.StatusCode },
            BadHttpRequestException b => new ProblemDetails { Title = "bad_request", Detail = b.Message, Status = StatusCodes.Status400BadRequest },
            _ => null,
        };
        if (details is null)
            return false;

        context.Response.StatusCode = details.Status!.Value;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = details, Exception = exception });
    }
}
