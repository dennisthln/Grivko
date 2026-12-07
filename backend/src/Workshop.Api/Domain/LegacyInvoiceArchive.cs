using System.Text.Json;

namespace Workshop.Api.Domain;

/// <summary>Read-only storage representation of an imported source invoice.</summary>
public sealed class LegacyInvoiceArchive
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string SourceSystem { get; set; }
    public required string SourceDocumentId { get; set; }
    public required string SourceDocumentType { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateTime InvoiceDate { get; set; }
    public required string SourceStatus { get; set; }
    public string? Currency { get; set; }
    public decimal TotalAmount { get; set; }
    public required string SourceTotalLexical { get; set; }
    public required JsonDocument CustomerSnapshotJson { get; set; }
    public required JsonDocument InvoiceLinesSnapshotJson { get; set; }
    public JsonDocument? SourcePaymentSnapshotJson { get; set; }
    public required string LineReconciliationStatus { get; set; }
    public required JsonDocument SourceValidationFlagsJson { get; set; }
    public byte[]? PdfBytes { get; set; }
    public string? PdfSha256 { get; set; }
    public required string PdfMatchStatus { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
}
