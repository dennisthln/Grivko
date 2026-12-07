namespace Workshop.Api.Domain;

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
