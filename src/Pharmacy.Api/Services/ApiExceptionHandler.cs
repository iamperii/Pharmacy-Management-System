using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Pharmacy.Api.Services;

public sealed class DomainException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, detail) = exception switch
        {
            DomainException e => (e.Status, e.Message),
            DbUpdateConcurrencyException => (409, "Stock or product data changed. Refresh and retry."),
            DbUpdateException => (409, "The record conflicts with existing data or a database constraint."),
            _ => (500, "An unexpected error occurred.")
        };
        if (status == 500) logger.LogError(exception, "Request failed: {TraceId}", context.TraceIdentifier);
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = status == 500 ? "Server error" : "Request rejected", Detail = detail, Instance = context.Request.Path }, cancellationToken: ct);
        return true;
    }
}
