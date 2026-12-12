namespace Workshop.Api.Domain;

// Offers are a separate aggregate and deliberately have no invoice/payment relationships.
public sealed class Offer
{
    public Guid Id { get; set; } = Guid.NewGuid(); public Guid TenantId { get; set; } public Guid CustomerId { get; set; }
    public Guid? WorkOrderId { get; set; } public string Status { get; set; } = "Draft"; public string? OfferNumber { get; set; }
    public DateOnly OfferDate { get; set; } public DateOnly ValidUntil { get; set; } public string TemplateKey { get; set; } = "Classic";
    public string? Notes { get; set; } public string? RecipientJson { get; set; } public string? SellerSnapshotJson { get; set; }
    public string? CustomerSnapshotJson { get; set; } public string? TaxProfileSnapshotJson { get; set; } public decimal NetTotal { get; set; }
    public decimal TaxTotal { get; set; } public decimal GrossTotal { get; set; } public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinalizedAt { get; set; } public Guid? FinalizedByUserId { get; set; }
    public ICollection<OfferItem> Items { get; set; } = []; public OfferArtifact? Artifact { get; set; }
}
public sealed class OfferItem
{
    public Guid Id { get; set; } = Guid.NewGuid(); public Guid TenantId { get; set; } public Guid OfferId { get; set; }
    public string Type { get; set; } = "Labor"; public string Description { get; set; } = ""; public decimal Quantity { get; set; }
    public string Unit { get; set; } = "Stk."; public decimal UnitNet { get; set; } public string DiscountKind { get; set; } = "None";
    public decimal DiscountValue { get; set; } public string TaxCategory { get; set; } = "StandardRate"; public decimal TaxRate { get; set; }
    public string? TaxReason { get; set; } public decimal Net { get; set; } public decimal Tax { get; set; } public decimal Gross { get; set; }
}
public sealed class OfferArtifact
{
    public Guid Id { get; set; } = Guid.NewGuid(); public Guid TenantId { get; set; } public Guid OfferId { get; set; }
    public byte[] Bytes { get; set; } = []; public string Sha256 { get; set; } = ""; public long ByteLength { get; set; }
    public string MimeType { get; set; } = "application/pdf"; public string GeneratorVersion { get; set; } = "offer-pdf-v1";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
public sealed class OfferAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid(); public Guid TenantId { get; set; } public Guid OfferId { get; set; }
    public Guid? ActorUserId { get; set; } public string Action { get; set; } = ""; public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public string? Details { get; set; }
}

public sealed class BillingProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public required string SellerLegalName { get; set; }
    public required string Street { get; set; }
    public required string PostalCode { get; set; }
    public required string City { get; set; }
    public required string CountryCode { get; set; }
    public string? TaxNumber { get; set; }
    public string? VatId { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? BankName { get; set; }
    public string? Iban { get; set; }
    public string? Bic { get; set; }
    public required string TaxRegime { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public required string TaxPolicyVersion { get; set; }
    public string? SmallBusinessWording { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class InvoiceTaxSummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; set; }
    public required string TaxCategory { get; set; }
    public decimal TaxRate { get; set; }
    public string? TaxReason { get; set; }
    public decimal TaxableBasis { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrossAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Invoice? Invoice { get; set; }
}

public sealed class InvoiceArtifact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; set; }
    public required string Format { get; set; }
    public required byte[] ArtifactBytes { get; set; }
    public required string Sha256 { get; set; }
    public long ByteLength { get; set; }
    public required string MimeType { get; set; }
    public required string GeneratorVersion { get; set; }
    public string? TemplateVersion { get; set; }
    public string? ValidationStatus { get; set; }
    public string? ValidatorVersion { get; set; }
    public string? RulesetVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Invoice? Invoice { get; set; }
}

public sealed class InvoiceRelation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid SourceInvoiceId { get; set; }
    public Guid TargetInvoiceId { get; set; }
    public required string RelationType { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class InvoiceSettlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid FinalInvoiceId { get; set; }
    public Guid AdvanceInvoiceId { get; set; }
    public required string TaxCategory { get; set; }
    public decimal TaxRate { get; set; }
    public string? TaxReason { get; set; }
    public decimal AllocatedAmount { get; set; }
    public decimal AllocatedTaxAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedByUserId { get; set; }
}

public sealed class PaymentEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; set; }
    public required string EventType { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public required string Method { get; set; }
    public string? ExternalReference { get; set; }
    public string? Note { get; set; }
    public Guid ActorUserId { get; set; }
    public string? Reason { get; set; }
    public Guid? ReversesEventId { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Invoice? Invoice { get; set; }
    public PaymentEvent? ReversesEvent { get; set; }
}

public sealed class InvoiceAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid CorrelationId { get; set; }
    public required string Action { get; set; }
    public required string ResourceType { get; set; }
    public Guid? ResourceId { get; set; }
    public string? BeforeHash { get; set; }
    public string? AfterHash { get; set; }
    public string? SafeDiffJson { get; set; }
}

public sealed class InvoiceExportEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid CorrelationId { get; set; }
    public required string Format { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public int RowCount { get; set; }
    public required string ContentSha256 { get; set; }
}

public sealed class BillingIdempotency
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid PrincipalId { get; set; }
    public required string Operation { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string RequestSha256 { get; set; }
    public int HttpStatus { get; set; }
    public required string ResponseJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
