using System.Collections.Concurrent;
using System.Text;
using Invoicing.Api.Invoices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Invoicing.Api.IntegrationTests.Export;

/// <summary>Host with the export feature on and a rate limit high enough not to interfere.</summary>
public class ExportEnabledFactory : WebApplicationFactory<Program>
{
    public CapturingLoggerProvider Logs { get; } = new();

    protected virtual int RateLimitPerMinute => 100_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(InvoiceExportApi.FeatureFlag, "true");
        builder.UseSetting("Export:RateLimitPerMinute", RateLimitPerMinute.ToString());
        builder.ConfigureServices(s => s.AddLogging(l => l.AddProvider(Logs)));
    }
}

public class LowRateLimitExportFactory : ExportEnabledFactory
{
    protected override int RateLimitPerMinute => 2;
}

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(string Category, string Message, IReadOnlyDictionary<string, object?> State)> Entries { get; } = new();

    public IEnumerable<IReadOnlyDictionary<string, object?>> Audit =>
        Entries.Where(e => e.Category == InvoiceExportApi.AuditCategory).Select(e => e.State);

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    public void Dispose() { }

    private sealed class CapturingLogger(string category, CapturingLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var values = state as IEnumerable<KeyValuePair<string, object?>> ?? [];
            provider.Entries.Enqueue((category, formatter(state, exception), values.ToDictionary(kv => kv.Key, kv => kv.Value)));
        }
    }
}

internal static class Csv
{
    public static List<List<string>> Parse(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body.AsSpan(HasBom(body) ? 3 : 0));
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else field.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                record.Add(field.ToString()); field.Clear(); records.Add(record); record = []; i++;
            }
            else field.Append(c);
        }
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }

    public static bool HasBom(byte[] body) => body.Length >= 3 && body[0] == 0xEF && body[1] == 0xBB && body[2] == 0xBF;
}
