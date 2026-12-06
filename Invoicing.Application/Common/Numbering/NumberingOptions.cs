using Invoicing.Domain.Numbering;

namespace Invoicing.Application.Common.Numbering;

/// <summary>Prefix per numbering series (SPEC-003 BR-8, ADR-005 decision 7).</summary>
public sealed class NumberingOptions
{
    public const string SectionName = "Numbering";

    public string InvoicePrefix { get; set; } = "INV";
    public string CreditNotePrefix { get; set; } = "CN";

    public string PrefixFor(DocumentSeries series) => series switch
    {
        DocumentSeries.Invoice => InvoicePrefix,
        DocumentSeries.CreditNote => CreditNotePrefix,
        _ => throw new ArgumentOutOfRangeException(nameof(series), series, null)
    };

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        foreach (var (name, prefix) in new[] { (nameof(InvoicePrefix), InvoicePrefix), (nameof(CreditNotePrefix), CreditNotePrefix) })
            if (!DocumentNumber.IsValidPrefix(prefix))
                errors.Add($"{SectionName}:{name} '{prefix}' is invalid: use 1-{DocumentNumber.MaxPrefixLength} characters from A-Z and 0-9.");

        if (InvoicePrefix == CreditNotePrefix)
            errors.Add($"{SectionName}: every series needs its own prefix, but both use '{InvoicePrefix}'.");

        return errors;
    }

    /// <summary>Returns this instance, or throws if it is invalid, so the app fails to start (SEC-7).</summary>
    public NumberingOptions EnsureValid()
    {
        var errors = Validate();
        if (errors.Count > 0)
            throw new InvalidOperationException("Invalid numbering configuration. " + string.Join(" ", errors));
        return this;
    }
}
