namespace Workshop.Api.Domain;

public sealed class LetterSettings : TenantEntity
{
    public bool Enabled { get; set; } = true;
    public string CompanyName { get; set; } = "";
    public string? SenderLine { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? TaxNumber { get; set; }
    public string? BankDetails { get; set; }
    public string? FooterText { get; set; }
    public string? LogoDataUrl { get; set; }
}

public sealed class Letter : TenantEntity
{
    public required string Title { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientCompany { get; set; }
    public string? RecipientStreet { get; set; }
    public string? RecipientPostalCode { get; set; }
    public string? RecipientCity { get; set; }
    public string? RecipientEmail { get; set; }
    public string? Subject { get; set; }
    public required string Body { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public string Status { get; set; } = "DRAFT";
    public int Version { get; set; } = 1;
    public string? Template { get; set; }
    public string? Layout { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? ParentLetterId { get; set; }
    public string? RecipientSnapshot { get; set; }
    public string? SenderSnapshot { get; set; }
    public string? BodyDocument { get; set; }
    public string? ContextSnapshot { get; set; }
    public DateTimeOffset? FinalizedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public string? RendererVersion { get; set; }
    public string? PdfSha256 { get; set; }
    public string LegacyStatus { get; set; } = "NONE";
    public bool LegacyReviewRequired { get; set; }
}

public sealed class LetterAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid LetterId { get; set; }
    public Guid ActorUserId { get; set; }
    public required string EventType { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string Details { get; set; } = "{}";
}
