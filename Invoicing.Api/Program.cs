using Invoicing.Api;
using Invoicing.Api.Customer;
using Invoicing.Api.ErrorHandling;
using Invoicing.Api.Invoices;
using Invoicing.Application;
using Invoicing.Application.Common.Numbering;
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

app.RegisterInvoiceApi();
app.RegisterCustomerApi();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    DbInitializer.Initialize(dbContext, scope.ServiceProvider.GetRequiredService<NumberingOptions>(),
        app.Logger);
}

app.Run();

// Exposes the entry point to WebApplicationFactory in the integration tests.
public partial class Program;