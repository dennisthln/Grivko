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
}
