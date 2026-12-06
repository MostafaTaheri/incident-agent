namespace IncidentInvestigator.Api.Middlewares;

public static class MiddlewareRegistration
{
    /// <summary>Correlation id first, so the exception handler and the logs can use it.</summary>
    public static IApplicationBuilder UseGlobalExceptionHandler(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>().UseMiddleware<ExceptionsMiddleware>();

    /// <summary>Empty 400/401/403/404 responses (auth failures, unknown routes) get the same envelope as handled errors.</summary>
    public static IApplicationBuilder UseEnvelopeStatusCodePages(this IApplicationBuilder app) =>
        app.UseStatusCodePages(context =>
        {
            var status = context.HttpContext.Response.StatusCode;
            var (code, message) = status switch
            {
                StatusCodes.Status400BadRequest => ("ValidationError", "The request is malformed."), // minimal-API binding failures set 400 without throwing
                StatusCodes.Status401Unauthorized => ("Unauthorized", "Authentication is required."),
                StatusCodes.Status403Forbidden => ("PermissionDenied", "Permission denied."),
                StatusCodes.Status404NotFound => ("NotFound", "The resource was not found."),
                _ => ("Error", $"The request failed with status {status}.")
            };
            return ExceptionsMiddleware.WriteAsync(context.HttpContext, status, code, message, []);
        });
}
