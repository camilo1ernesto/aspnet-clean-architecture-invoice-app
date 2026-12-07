namespace Invoicing.Application.Invoices.ExportInvoices;

/// <summary>Export settings (SPEC-002 BR-11, ISC-3; ADR-004 decision 5). Validated at startup.</summary>
public sealed class ExportOptions
{
    public const string SectionName = "Export";

    /// <summary>The single system-wide ISO 4217 currency code until a Money ADR adds currency to invoices.</summary>
    public string? Currency { get; set; }

    /// <summary>Exports allowed per client IP per minute (ISC-3).</summary>
    public int RateLimitPerMinute { get; set; } = 5;

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Currency is not { Length: 3 } || !Currency.All(c => c is >= 'A' and <= 'Z'))
            errors.Add($"{SectionName}:Currency '{Currency}' is invalid: use a 3-letter ISO 4217 code such as EUR.");
        if (RateLimitPerMinute <= 0)
            errors.Add($"{SectionName}:RateLimitPerMinute must be greater than zero.");
        return errors;
    }

    public ExportOptions EnsureValid()
    {
        var errors = Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("Invalid export configuration. " + string.Join(" ", errors));
        return this;
    }
}
