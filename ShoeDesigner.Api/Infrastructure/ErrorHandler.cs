using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShoeDesigner.Business;

namespace ShoeDesigner.Api.Infrastructure;

public class ErrorHandler(ILogger<ErrorHandler> logger, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception ex, CancellationToken ct)
    {
        var (status, message) = ex switch
        {
            AppException app => (app.Status, app.Message),
            BadHttpRequestException bad => (400, bad.Message),
            _ => (500, "An unexpected error occurred.")
        };
        if (status == 500) logger.LogError(ex, "Unhandled error");
        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Detail = message }
        });
    }
}
