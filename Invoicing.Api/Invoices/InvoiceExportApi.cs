using Invoicing.Application.Common.Exceptions;
using Invoicing.Application.Invoices.ExportInvoices;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Invoicing.Api.Invoices;

/// <summary>
/// GET /invoices/export (SPEC-002, ADR-004). Ships before authentication with interim controls:
/// feature flag (ISC-1), per-IP rate limit (ISC-3) and an audit log entry per attempt (ISC-4, SEC-7).
/// </summary>
public static class InvoiceExportApi
{
    public const string FeatureFlag = "Features:InvoiceExport";
    public const string RateLimitPolicy = "invoice-export";
    public const string AuditCategory = "Invoicing.Audit.InvoiceExport";
    internal const string RowsWrittenItemKey = "invoice-export-rows-written";

    public static void RegisterInvoiceExportApi(this WebApplication app)
    {
        // ISC-1: not mapped at all unless enabled, so the route returns 404 by default.
        if (!app.Configuration.GetValue<bool>(FeatureFlag)) return;

        app.MapGet("/invoices/export", async (
                [FromQuery] string? level,
                [FromQuery] string? format,
                [FromQuery(Name = "status")] string[]? statuses,
                [FromQuery] Guid? customerId,
                [FromQuery] string? createdFrom,
                [FromQuery] string? createdTo,
                HttpContext httpContext,
                IMediator mediator,
                CancellationToken cancellationToken) =>
            {
                var export = await mediator.Send(
                    new ExportInvoicesQuery(level, format, statuses, customerId, createdFrom, createdTo),
                    cancellationToken);
                httpContext.Response.Headers.CacheControl = "no-store";
                return Results.Stream(
                    async stream => httpContext.Items[RowsWrittenItemKey] =
                        await export.WriteToAsync(stream, cancellationToken),
                    export.ContentType,
                    export.FileName);
            })
            .AddEndpointFilter<InvoiceExportAuditFilter>()
            .RequireRateLimiting(RateLimitPolicy)
            .WithName("ExportInvoices");
    }
}

/// <summary>
/// Writes one audit entry per export attempt: actor, client IP, parameters, row count and outcome, never row
/// data (SEC-7, SEC-10). A successful request is audited only after the body has been streamed, with the rows
/// actually written; a failure or client abort during streaming gets its own outcome. It only observes: errors
/// are rethrown unchanged for the ADR-003 handler.
/// </summary>
internal sealed class InvoiceExportAuditFilter(ILoggerFactory loggerFactory) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        object? result;
        try
        {
            result = await next(context);
        }
        catch (BusinessRuleViolationException ex)
        {
            InvoiceExportAudit.Write(loggerFactory, http, ex.Code, null);
            throw;
        }
        catch (Exception)
        {
            InvoiceExportAudit.Write(loggerFactory, http, InvoiceExportAudit.Error, null);
            throw;
        }

        return result is IResult inner ? new AuditedResult(inner, loggerFactory) : result;
    }

    private sealed class AuditedResult(IResult inner, ILoggerFactory loggerFactory) : IResult
    {
        public async Task ExecuteAsync(HttpContext http)
        {
            try
            {
                await inner.ExecuteAsync(http);
            }
            catch (Exception) when (http.RequestAborted.IsCancellationRequested)
            {
                InvoiceExportAudit.Write(loggerFactory, http, InvoiceExportAudit.Aborted, RowsWritten(http));
                throw;
            }
            catch (Exception)
            {
                InvoiceExportAudit.Write(loggerFactory, http, InvoiceExportAudit.Error, RowsWritten(http));
                throw;
            }

            InvoiceExportAudit.Write(loggerFactory, http, InvoiceExportAudit.Success, RowsWritten(http));
        }

        private static int? RowsWritten(HttpContext http) =>
            http.Items[InvoiceExportApi.RowsWrittenItemKey] as int?;
    }
}

internal static class InvoiceExportAudit
{
    public const string Success = "success";
    public const string Error = "error";
    public const string Aborted = "aborted";
    public const string RateLimited = "rate_limited";

    // Parameters are logged truncated so an oversized query string cannot flood the log (security review A1).
    private const int MaxParametersLength = 512;

    public static void Write(ILoggerFactory loggerFactory, HttpContext http, string outcome, int? rowCount)
    {
        var parameters = http.Request.QueryString.Value ?? "";
        if (parameters.Length > MaxParametersLength) parameters = parameters[..MaxParametersLength] + "…";

        loggerFactory.CreateLogger(InvoiceExportApi.AuditCategory).LogInformation(
            "Invoice export attempt by {Actor} from {ClientIp}: outcome {Outcome}, rows {RowCount}, parameters {Parameters}",
            "anonymous",
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            outcome,
            rowCount,
            parameters);
    }
}
