using Invoicing.Api;
using Invoicing.Api.Customer;
using Invoicing.Api.ErrorHandling;
using Invoicing.Api.Invoices;
using Invoicing.Application;
using System.Threading.RateLimiting;
using Invoicing.Application.Common.Numbering;
using Invoicing.Application.Invoices.ExportInvoices;
using Invoicing.Infrastructure;
using Invoicing.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddApplication();
builder.Services.AddInfrastructure();
// Prefixes per numbering series, validated when first resolved at startup (SPEC-003 BR-8, SEC-7).
builder.Services.AddSingleton(sp => (sp.GetRequiredService<IConfiguration>()
        .GetSection(NumberingOptions.SectionName).Get<NumberingOptions>() ?? new NumberingOptions())
    .EnsureValid());
// Currency and rate limit for the invoice export, validated at startup (SPEC-002 BR-11, ISC-3).
builder.Services.AddSingleton(sp => (sp.GetRequiredService<IConfiguration>()
        .GetSection(ExportOptions.SectionName).Get<ExportOptions>() ?? new ExportOptions())
    .EnsureValid());
// ISC-3: fixed window per client IP. Rejections are audited (ISC-4).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InvoiceExportApi.RateLimitPolicy, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = http.RequestServices.GetRequiredService<ExportOptions>().RateLimitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.OnRejected = (context, _) =>
    {
        InvoiceExportAudit.Write(context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>(),
            context.HttpContext, InvoiceExportAudit.RateLimited, null);
        return ValueTask.CompletedTask;
    };
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApplicationExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseRateLimiter();

app.RegisterInvoiceApi();
app.RegisterInvoiceExportApi();
app.RegisterCustomerApi();

// Fail at startup, not on first use, if export settings are invalid (SPEC-002 criterion 13).
app.Services.GetRequiredService<ExportOptions>();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    DbInitializer.Initialize(dbContext, scope.ServiceProvider.GetRequiredService<NumberingOptions>(),
        app.Logger);
}

app.Run();

// Exposes the entry point to WebApplicationFactory in the integration tests.
public partial class Program;