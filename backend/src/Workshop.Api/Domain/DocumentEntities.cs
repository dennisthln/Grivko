namespace Workshop.Api.Domain;

public sealed class DocumentRecord : TenantEntity
{
    public required string FileName { get; set; }
    public required string Title { get; set; }
    public string Category { get; set; } = "Sonstiges";
    public string? Tags { get; set; }
    public string? SourceSystem { get; set; }
    public string? ExternalId { get; set; }
    public DateOnly? DocumentDate { get; set; }
    public string ContentType { get; set; } = "application/octet-stream";
    public byte[]? Content { get; set; }
    public long SizeBytes { get; set; }
    public Guid UploadedByUserId { get; set; }
    public Guid? LetterId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public bool IsArchived { get; set; }
}

public sealed class DocumentIntegrationKey : TenantEntity
{
    public required string Name { get; set; }
    public required string KeyHash { get; set; }
    public Guid CreatedByUserId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastUsedAt { get; set; }
}
