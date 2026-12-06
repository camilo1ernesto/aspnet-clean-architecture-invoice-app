namespace Invoicing.Domain.Numbering;

/// <summary>An independent numbering series (SPEC-003 BR-9). Each series has its own counter and prefix.</summary>
public enum DocumentSeries
{
    Invoice,
    CreditNote
}
