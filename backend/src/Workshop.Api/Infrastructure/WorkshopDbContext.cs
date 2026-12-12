using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;

namespace Workshop.Api.Infrastructure;

public sealed class WorkshopDbContext(DbContextOptions<WorkshopDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<WorkshopBranding> WorkshopBrandings => Set<WorkshopBranding>();
    public DbSet<WorkshopBrandingCleanup> WorkshopBrandingCleanups => Set<WorkshopBrandingCleanup>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AttendanceEntry> AttendanceEntries => Set<AttendanceEntry>();
    public DbSet<BreakEntry> BreakEntries => Set<BreakEntry>();
    public DbSet<AttendanceAdjustment> AttendanceAdjustments => Set<AttendanceAdjustment>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<TimeClockDevice> TimeClockDevices => Set<TimeClockDevice>();
    public DbSet<TimeClockProvisioningAudit> TimeClockProvisioningAudits => Set<TimeClockProvisioningAudit>();
    public DbSet<EmployeeRfidCard> EmployeeRfidCards => Set<EmployeeRfidCard>();
    public DbSet<RfidAssignmentSession> RfidAssignmentSessions => Set<RfidAssignmentSession>();
    public DbSet<RfidAssignmentScanReceipt> RfidAssignmentScanReceipts => Set<RfidAssignmentScanReceipt>();
    public DbSet<RfidAssignmentAudit> RfidAssignmentAudits => Set<RfidAssignmentAudit>();
    public DbSet<TimeClockSyncEvent> TimeClockSyncEvents => Set<TimeClockSyncEvent>();
    public DbSet<TimeClockSnapshotCard> TimeClockSnapshotCards => Set<TimeClockSnapshotCard>();
    public DbSet<TimeClockFirmware> TimeClockFirmwares => Set<TimeClockFirmware>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleOwnership> VehicleOwnerships => Set<VehicleOwnership>();
    public DbSet<ServiceSite> ServiceSites => Set<ServiceSite>();
    public DbSet<ServiceJob> ServiceJobs => Set<ServiceJob>();
    public DbSet<ServiceJobAssignment> ServiceJobAssignments => Set<ServiceJobAssignment>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderAssignment> WorkOrderAssignments => Set<WorkOrderAssignment>();
    public DbSet<WorkOrderOperation> WorkOrderOperations => Set<WorkOrderOperation>();
    public DbSet<WorkOrderLineItem> WorkOrderLineItems => Set<WorkOrderLineItem>();
    public DbSet<WorkOrderApproval> WorkOrderApprovals => Set<WorkOrderApproval>();
    public DbSet<WorkOrderActivity> WorkOrderActivities => Set<WorkOrderActivity>();
    public DbSet<WorkOrderChecklistItem> WorkOrderChecklistItems => Set<WorkOrderChecklistItem>();
    public DbSet<VehicleReception> VehicleReceptions => Set<VehicleReception>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryStock> InventoryStocks => Set<InventoryStock>();
    public DbSet<PartReservation> PartReservations => Set<PartReservation>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferItem> OfferItems => Set<OfferItem>();
    public DbSet<OfferArtifact> OfferArtifacts => Set<OfferArtifact>();
    public DbSet<OfferAuditEvent> OfferAuditEvents => Set<OfferAuditEvent>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<BillingProfile> BillingProfiles => Set<BillingProfile>();
    public DbSet<InvoiceTaxSummary> InvoiceTaxSummaries => Set<InvoiceTaxSummary>();
    public DbSet<InvoiceArtifact> InvoiceArtifacts => Set<InvoiceArtifact>();
    public DbSet<InvoiceRelation> InvoiceRelations => Set<InvoiceRelation>();
    public DbSet<InvoiceSettlement> InvoiceSettlements => Set<InvoiceSettlement>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<InvoiceAuditEvent> InvoiceAuditEvents => Set<InvoiceAuditEvent>();
    public DbSet<InvoiceExportEvent> InvoiceExportEvents => Set<InvoiceExportEvent>();
    public DbSet<LegacyInvoiceArchive> LegacyInvoiceArchives => Set<LegacyInvoiceArchive>();
    public DbSet<BillingIdempotency> BillingIdempotencies => Set<BillingIdempotency>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OperationAssignment> OperationAssignments => Set<OperationAssignment>();
    public DbSet<WorkSession> WorkSessions => Set<WorkSession>();
    public DbSet<WorkTask> Tasks => Set<WorkTask>();
    public DbSet<TaskAssignment> TaskAssignments => Set<TaskAssignment>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<WorkshopResource> WorkshopResources => Set<WorkshopResource>();
    public DbSet<ResourceBooking> ResourceBookings => Set<ResourceBooking>();
    public DbSet<LetterSettings> LetterSettings => Set<LetterSettings>();
    public DbSet<Letter> Letters => Set<Letter>();
    public DbSet<LetterAuditEvent> LetterAuditEvents => Set<LetterAuditEvent>();
    public DbSet<DocumentRecord> Documents => Set<DocumentRecord>();
    public DbSet<DocumentIntegrationKey> DocumentIntegrationKeys => Set<DocumentIntegrationKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Offer>(e => { e.ToTable("offers"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.Id }); e.HasIndex(x => new { x.TenantId, x.OfferNumber }).IsUnique().HasFilter("\"OfferNumber\" IS NOT NULL"); e.HasIndex(x => new { x.TenantId, x.Status, x.OfferDate }); e.Property(x => x.Version).IsConcurrencyToken(); e.Property(x => x.RecipientJson).HasColumnType("jsonb"); e.Property(x => x.SellerSnapshotJson).HasColumnType("jsonb"); e.Property(x => x.CustomerSnapshotJson).HasColumnType("jsonb"); e.Property(x => x.TaxProfileSnapshotJson).HasColumnType("jsonb"); e.Property(x => x.NetTotal).HasPrecision(12,2); e.Property(x => x.TaxTotal).HasPrecision(12,2); e.Property(x => x.GrossTotal).HasPrecision(12,2); e.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict); e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.WorkOrderId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict); e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.FinalizedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict); e.HasMany(x => x.Items).WithOne().HasForeignKey(x => new { x.TenantId, x.OfferId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<OfferItem>(e => { e.ToTable("offer_items"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OfferId }); e.Property(x => x.Quantity).HasPrecision(12,3); foreach (var p in new[] { nameof(OfferItem.UnitNet), nameof(OfferItem.DiscountValue), nameof(OfferItem.TaxRate), nameof(OfferItem.Net), nameof(OfferItem.Tax), nameof(OfferItem.Gross) }) e.Property<decimal>(p).HasPrecision(12,2); });
        modelBuilder.Entity<OfferArtifact>(e => { e.ToTable("offer_artifacts"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OfferId }).IsUnique(); e.HasOne<Offer>().WithOne(x => x.Artifact).HasForeignKey<OfferArtifact>(x => new { x.TenantId, x.OfferId }).HasPrincipalKey<Offer>(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<OfferAuditEvent>(e => { e.ToTable("offer_audit_events"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OfferId, x.OccurredAt }); e.Property(x => x.Details).HasColumnType("jsonb"); e.HasOne<Offer>().WithMany().HasForeignKey(x => new { x.TenantId, x.OfferId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict); e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<Tenant>(e =>
        {
            e.ToTable("tenants");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
        });
        modelBuilder.Entity<Location>(e =>
        {
            e.ToTable("locations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            e.HasOne(x => x.Tenant).WithMany(x => x.Locations).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<WorkshopBranding>(e =>
        {
            e.ToTable("workshop_branding", table =>
            {
                table.HasCheckConstraint("CK_workshop_branding_relative_path", "\"RelativePath\" ~ '^[0-9a-f]{32}/[0-9a-f]{32}[.](png|jpg)$'");
                table.HasCheckConstraint("CK_workshop_branding_logo_size", "\"SizeBytes\" BETWEEN 1 AND 524288");
                table.HasCheckConstraint("CK_workshop_branding_content_type", "\"ContentType\" IN ('image/png', 'image/jpeg')");
                table.HasCheckConstraint("CK_workshop_branding_sha256", "\"Sha256\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint("CK_workshop_branding_dimensions", "\"Width\" BETWEEN 1 AND 4096 AND \"Height\" BETWEEN 1 AND 4096 AND (\"Width\"::bigint * \"Height\") <= 8388608");
            });
            e.HasKey(x => x.TenantId);
            e.Property(x => x.RelativePath).HasMaxLength(80).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(32).IsRequired();
            e.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<WorkshopBrandingCleanup>(e =>
        {
            e.ToTable("workshop_branding_cleanup", table =>
                table.HasCheckConstraint("CK_workshop_branding_cleanup_relative_path", "\"RelativePath\" ~ '^[0-9a-f]{32}/[0-9a-f]{32}[.](png|jpg)$'"));
            e.HasKey(x => x.Id);
            e.Property(x => x.RelativePath).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.RelativePath }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });
        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
            e.HasOne(x => x.User).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Membership>(e =>
        {
            e.ToTable("memberships");
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.UserId });
            e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany(x => x.Memberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Role>(e =>
        {
            e.ToTable("roles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Permission>(e =>
        {
            e.ToTable("permissions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
        });
        modelBuilder.Entity<Membership>().HasMany(x => x.Roles).WithMany(x => x.Memberships).UsingEntity("membership_roles");
        modelBuilder.Entity<Role>().HasMany(x => x.Permissions).WithMany(x => x.Roles).UsingEntity("role_permissions");

        modelBuilder.Entity<LetterSettings>(e =>
        {
            e.ToTable("letter_settings"); e.HasKey(x => x.Id); e.HasIndex(x => x.TenantId).IsUnique();
            e.Property(x => x.CompanyName).HasMaxLength(240).IsRequired(); e.Property(x => x.LogoDataUrl).HasColumnType("text"); e.Property(x => x.FooterText).HasMaxLength(2000);
        });
        modelBuilder.Entity<Letter>(e =>
        {
            e.ToTable("letters"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.Property(x => x.Title).HasMaxLength(240).IsRequired(); e.Property(x => x.Body).HasColumnType("text");
            e.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt });
            e.Property(x => x.Status).HasMaxLength(16).IsRequired().IsConcurrencyToken(); e.Property(x => x.Version).IsConcurrencyToken(); e.Property(x => x.TenantId).IsConcurrencyToken(); e.Property(x => x.LegacyReviewRequired).IsConcurrencyToken();
            e.Property(x => x.Template).HasMaxLength(40); e.Property(x => x.Layout).HasMaxLength(24);
            e.Property(x => x.RecipientSnapshot).HasColumnType("jsonb"); e.Property(x => x.SenderSnapshot).HasColumnType("jsonb");
            e.Property(x => x.BodyDocument).HasColumnType("jsonb"); e.Property(x => x.ContextSnapshot).HasColumnType("jsonb");
            e.Property(x => x.CancellationReason).HasMaxLength(1000); e.Property(x => x.RendererVersion).HasMaxLength(80); e.Property(x => x.PdfSha256).HasMaxLength(64);
        });
        modelBuilder.Entity<LetterAuditEvent>(e => { e.ToTable("letter_audit_events"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.LetterId, x.OccurredAt }); e.Property(x => x.EventType).HasMaxLength(32).IsRequired(); e.Property(x => x.Details).HasColumnType("jsonb").IsRequired(); });
        modelBuilder.Entity<DocumentRecord>(e =>
        {
            e.ToTable("documents"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.IsArchived, x.CreatedAt }); e.HasIndex(x => new { x.TenantId, x.LetterId }).IsUnique().HasFilter("\"LetterId\" IS NOT NULL");
            e.Property(x => x.Title).HasMaxLength(240).IsRequired(); e.Property(x => x.FileName).HasMaxLength(255).IsRequired(); e.Property(x => x.Category).HasMaxLength(80).IsRequired(); e.Property(x => x.Tags).HasMaxLength(1000); e.Property(x => x.SourceSystem).HasMaxLength(120); e.Property(x => x.ExternalId).HasMaxLength(240); e.Property(x => x.ContentType).HasMaxLength(160).IsRequired(); e.Property(x => x.Content).HasColumnType("bytea");
        });
        modelBuilder.Entity<DocumentIntegrationKey>(e => { e.ToTable("document_integration_keys"); e.HasKey(x => x.Id); e.HasIndex(x => x.KeyHash).IsUnique(); e.Property(x => x.Name).HasMaxLength(160).IsRequired(); e.Property(x => x.KeyHash).HasMaxLength(128).IsRequired(); e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<LegacyInvoiceArchive>(e =>
        {
            e.ToTable("legacy_invoice_archive"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id"); e.Property(x => x.TenantId).HasColumnName("TenantId");
            e.Property(x => x.SourceSystem).HasColumnName("SourceSystem").HasMaxLength(120).IsRequired();
            e.Property(x => x.SourceDocumentId).HasColumnName("SourceDocumentId").HasMaxLength(128).IsRequired();
            e.Property(x => x.SourceDocumentType).HasColumnName("SourceDocumentType").HasMaxLength(40).IsRequired();
            e.Property(x => x.InvoiceNumber).HasColumnName("InvoiceNumber").HasMaxLength(255);
            e.Property(x => x.InvoiceDate).HasColumnName("InvoiceDate").HasColumnType("timestamp without time zone").IsRequired();
            e.Property(x => x.SourceStatus).HasColumnName("SourceStatus").HasColumnType("text").IsRequired();
            e.Property(x => x.Currency).HasColumnName("Currency").HasColumnType("character(3)");
            e.Property(x => x.TotalAmount).HasColumnName("TotalAmount").HasColumnType("numeric(20,16)").IsRequired();
            e.Property(x => x.SourceTotalLexical).HasColumnName("SourceTotalLexical").HasColumnType("text").IsRequired();
            e.Property(x => x.CustomerSnapshotJson).HasColumnName("CustomerSnapshotJson").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.InvoiceLinesSnapshotJson).HasColumnName("InvoiceLinesSnapshotJson").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.SourcePaymentSnapshotJson).HasColumnName("SourcePaymentSnapshotJson").HasColumnType("jsonb");
            e.Property(x => x.LineReconciliationStatus).HasColumnName("LineReconciliationStatus").HasMaxLength(24).IsRequired();
            e.Property(x => x.SourceValidationFlagsJson).HasColumnName("SourceValidationFlagsJson").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.PdfBytes).HasColumnName("PdfBytes").HasColumnType("bytea");
            e.Property(x => x.PdfSha256).HasColumnName("PdfSha256").HasMaxLength(64);
            e.Property(x => x.PdfMatchStatus).HasColumnName("PdfMatchStatus").HasMaxLength(40).IsRequired();
            e.Property(x => x.ImportedAt).HasColumnName("ImportedAt").HasColumnType("timestamp with time zone").IsRequired();
            e.HasIndex(x => new { x.TenantId, x.InvoiceDate, x.Id });
        });
        modelBuilder.Entity<Employee>(e =>
        {
            e.ToTable("employees"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeNumber }).IsUnique();
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.LastName, x.FirstName }); e.Property(x => x.WeeklyTargetHours).HasPrecision(5, 2); e.Property(x => x.WorkScheduleHours).HasPrecision(6, 2);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.StartDate, x.EndDate });
            e.Property(x => x.Note).HasMaxLength(2000); e.Property(x => x.ReviewComment).HasMaxLength(2000); e.Property(x => x.HoursPerDay).HasPrecision(5, 2);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AttendanceEntry>(e =>
        {
            e.ToTable("attendance_entries"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status });
            e.Property(x => x.Type).HasConversion<int>();
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TimeClockDevice).WithMany().HasForeignKey(x => x.TimeClockDeviceId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<BreakEntry>(e =>
        {
            e.ToTable("break_entries"); e.HasKey(x => x.Id); e.HasOne(x => x.AttendanceEntry).WithMany(x => x.Breaks).HasForeignKey(x => x.AttendanceEntryId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AttendanceAdjustment>(e =>
        {
            e.ToTable("attendance_adjustments"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt });
            e.HasOne(x => x.AttendanceEntry).WithMany().HasForeignKey(x => x.AttendanceEntryId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.RequiredReason).HasMaxLength(2000).IsRequired();
            e.Property(x => x.RequestedValues).IsRequired();
        });
        modelBuilder.Entity<TimeClockDevice>(e => { e.ToTable("time_clock_devices"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.ApiKeyHash }).IsUnique(); e.HasIndex(x => x.DeviceId).IsUnique().HasFilter("\"DeviceId\" IS NOT NULL"); e.HasIndex(x => new { x.TenantId, x.HardwareId }).IsUnique(); e.HasIndex(x => x.DeviceTokenHash).IsUnique().HasFilter("\"DeviceTokenHash\" IS NOT NULL"); e.Property(x => x.Name).HasMaxLength(160).IsRequired(); e.Property(x => x.ApiKeyHash).HasMaxLength(128).IsRequired(); e.Property(x => x.HardwareId).HasMaxLength(160).IsRequired(); e.Property(x => x.DeviceTokenHash).HasMaxLength(128); e.Property(x => x.DeviceStatus).HasConversion<int>(); e.Property(x => x.DeviceType).HasMaxLength(100).IsRequired(); e.Property(x => x.FirmwareVersion).HasMaxLength(100).IsRequired(); e.Property(x => x.UpdateStatus).HasMaxLength(80); e.Property(x => x.LastUpdateError).HasMaxLength(2000); e.Property(x => x.OfflineSnapshotHash).HasMaxLength(128); });
        modelBuilder.Entity<TimeClockProvisioningAudit>(e => { e.ToTable("time_clock_provisioning_audits"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OccurredAt }); e.Property(x => x.HardwareIdHash).HasMaxLength(128).IsRequired(); e.Property(x => x.Action).HasMaxLength(80).IsRequired(); e.Property(x => x.Outcome).HasMaxLength(120); });
        modelBuilder.Entity<EmployeeRfidCard>(e => { e.ToTable("employee_rfid_cards"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.CardKeyHash }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.EmployeeId }); e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict); e.Property(x => x.CardKeyHash).HasMaxLength(128).IsRequired(); e.Property(x => x.CardKeyCiphertext).HasMaxLength(2000); });
        modelBuilder.Entity<RfidAssignmentSession>(e => { e.ToTable("rfid_assignment_sessions"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.TimeClockDeviceId, x.Status }); e.HasIndex(x => new { x.TenantId, x.Id }).IsUnique(); e.Property(x => x.Status).HasConversion<int>(); e.Property(x => x.Outcome).HasMaxLength(120); e.Property(x => x.CardKeyHash).HasMaxLength(128); });
        modelBuilder.Entity<RfidAssignmentScanReceipt>(e => { e.ToTable("rfid_assignment_scan_receipts"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.TimeClockDeviceId, x.ScanId }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.RfidAssignmentSessionId, x.CreatedAt }); e.Property(x => x.ScanId).HasMaxLength(160).IsRequired(); e.Property(x => x.CardKeyHash).HasMaxLength(128).IsRequired(); e.Property(x => x.Result).HasMaxLength(40).IsRequired(); e.Property(x => x.Reason).HasMaxLength(120); e.Property(x => x.EmployeeName).HasMaxLength(320); });
        modelBuilder.Entity<RfidAssignmentAudit>(e => { e.ToTable("rfid_assignment_audits"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OccurredAt }); e.Property(x => x.Action).HasMaxLength(80).IsRequired(); e.Property(x => x.CardKeyHash).HasMaxLength(128); e.Property(x => x.Outcome).HasMaxLength(120); });
        modelBuilder.Entity<TimeClockSyncEvent>(e => { e.ToTable("time_clock_sync_events"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EventId }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.DeviceId, x.Sequence }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.Status, x.IsBlocking, x.CreatedAt }); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.OccurredAtUtc }); e.Property(x => x.EventId).HasMaxLength(240).IsRequired(); e.Property(x => x.DeviceId).HasMaxLength(160).IsRequired(); e.Property(x => x.CardKeyHash).HasMaxLength(128).IsRequired(); e.Property(x => x.Action).HasMaxLength(40).IsRequired(); e.Property(x => x.ReasonCode).HasMaxLength(120); e.Property(x => x.Message).HasMaxLength(2000); e.Property(x => x.ServerStatus).HasMaxLength(80); e.Property(x => x.OriginalPayload).HasColumnType("jsonb").IsRequired(); e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.SetNull); e.HasOne<AttendanceEntry>().WithMany().HasForeignKey(x => x.AttendanceEntryId).OnDelete(DeleteBehavior.SetNull); });
        modelBuilder.Entity<TimeClockSnapshotCard>(e => { e.ToTable("time_clock_snapshot_cards"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.TimeClockDeviceId, x.CardKeyHash }).IsUnique(); e.HasOne<TimeClockDevice>().WithMany().HasForeignKey(x => x.TimeClockDeviceId).OnDelete(DeleteBehavior.Cascade); e.Property(x => x.CardKeyHash).HasMaxLength(128).IsRequired(); e.Property(x => x.CardKeyCiphertext).HasMaxLength(2000).IsRequired(); });
        modelBuilder.Entity<TimeClockFirmware>(e => { e.ToTable("time_clock_firmwares"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.DeviceType, x.HardwareRevision, x.Version }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.DeviceType, x.HardwareRevision, x.IsPublished, x.IsActive }); e.Property(x => x.Version).HasMaxLength(100).IsRequired(); e.Property(x => x.DeviceType).HasMaxLength(100).IsRequired(); e.Property(x => x.HardwareRevision).HasMaxLength(100); e.Property(x => x.FilePath).HasMaxLength(500).IsRequired(); e.Property(x => x.Sha256).HasMaxLength(128).IsRequired(); e.Property(x => x.ReleaseNotes).HasMaxLength(4000); e.Property(x => x.Signature).HasMaxLength(2000); e.Property(x => x.SignatureAlgorithm).HasMaxLength(100); e.Property(x => x.SigningKeyId).HasMaxLength(160); });
        modelBuilder.Entity<Customer>(e =>
        {
            e.ToTable("customers"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.Id }); e.HasIndex(x => new { x.TenantId, x.CustomerNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.LastName, x.CompanyName });
        });
        modelBuilder.Entity<CustomerContact>(e =>
        {
            e.ToTable("customer_contacts"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.LastName, x.FirstName });
            e.HasOne(x => x.Customer).WithMany(x => x.Contacts).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.FirstName).HasMaxLength(160).IsRequired(); e.Property(x => x.LastName).HasMaxLength(160).IsRequired();
        });
        modelBuilder.Entity<Vehicle>(e =>
        {
            e.ToTable("vehicles"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.Vin }); e.HasIndex(x => new { x.TenantId, x.LicensePlate });
        });
        modelBuilder.Entity<VehicleOwnership>(e =>
        {
            e.ToTable("vehicle_ownerships"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.VehicleId, x.StartedOn });
            e.HasOne(x => x.Vehicle).WithMany(x => x.Ownerships).HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany(x => x.VehicleOwnerships).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ServiceSite>(e =>
        {
            e.ToTable("service_sites"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasAlternateKey(x => new { x.TenantId, x.CustomerId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.Name });
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Street).HasMaxLength(240);
            e.Property(x => x.PostalCode).HasMaxLength(32);
            e.Property(x => x.City).HasMaxLength(160);
            e.Property(x => x.AccessNotes).HasMaxLength(2000);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ServiceJob>(e =>
        {
            e.ToTable("service_jobs"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.ScheduledStart });
            e.HasIndex(x => new { x.TenantId, x.CustomerId, x.CreatedAt });
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Status).HasConversion<int>();
            e.Property(x => x.Priority).HasConversion<int>();
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ServiceSite).WithMany(x => x.Jobs).HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ServiceSiteId }).HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ServiceJobAssignment>(e =>
        {
            e.ToTable("service_job_assignments"); e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.ServiceJobId, x.EmployeeId }).IsUnique();
            e.HasOne(x => x.ServiceJob).WithMany(x => x.Assignments).HasForeignKey(x => new { x.TenantId, x.ServiceJobId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => new { x.TenantId, x.EmployeeId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<WorkOrder>(e =>
        {
            e.ToTable("work_orders"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.Id }); e.HasIndex(x => new { x.TenantId, x.OrderNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.Status, x.ScheduledStart });
            e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<WorkOrderAssignment>(e => { e.ToTable("work_order_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.EmployeeId }).IsUnique(); });
        modelBuilder.Entity<WorkOrderOperation>(e => { e.ToTable("work_order_operations"); e.HasKey(x => x.Id); e.HasOne(x => x.WorkOrder).WithMany(x => x.Operations).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<WorkOrderLineItem>(e => { e.ToTable("work_order_line_items"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId }); e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.UnitPriceNet).HasPrecision(12, 2); e.Property(x => x.TaxRate).HasPrecision(5, 2); e.HasOne(x => x.WorkOrder).WithMany(x => x.LineItems).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull); });
        modelBuilder.Entity<Supplier>(e => { e.ToTable("suppliers"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.Name }); e.HasIndex(x => new { x.TenantId, x.SupplierNumber }).IsUnique().HasFilter("\"SupplierNumber\" IS NOT NULL"); });
        modelBuilder.Entity<Product>(e => { e.ToTable("products"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.PartNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.Barcode }); e.Property(x => x.MinimumStock).HasPrecision(12, 3); e.Property(x => x.PurchasePriceNet).HasPrecision(12, 2); e.Property(x => x.SalesPriceNet).HasPrecision(12, 2); e.Property(x => x.TaxRate).HasPrecision(5, 2); e.HasOne(x => x.Supplier).WithMany(x => x.Products).HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull); });
        modelBuilder.Entity<InventoryStock>(e => { e.ToTable("inventory_stocks"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.ProductId, x.LocationId }).IsUnique(); e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.ReservedQuantity).HasPrecision(12, 3); e.HasOne(x => x.Product).WithMany(x => x.Stocks).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade); e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<PartReservation>(e => { e.ToTable("part_reservations"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.Status }); e.Property(x => x.Quantity).HasPrecision(12, 3); e.HasOne(x => x.WorkOrder).WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict); e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict); e.HasOne(x => x.ShortageTask).WithMany().HasForeignKey(x => x.ShortageTaskId).OnDelete(DeleteBehavior.SetNull); });
        modelBuilder.Entity<StockMovement>(e => { e.ToTable("stock_movements"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.ProductId, x.CreatedAt }); e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.UnitPriceNet).HasPrecision(12, 2); e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict); e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict); e.HasOne(x => x.WorkOrder).WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.SetNull); });
        modelBuilder.Entity<Invoice>(e =>
        {
            e.ToTable("invoices"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.InvoiceNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.CustomerId, x.IssueDate });
            e.Property(x => x.InvoiceNumber).HasMaxLength(80).IsRequired(false); e.Property(x => x.Kind).HasMaxLength(24);
            e.Property(x => x.Currency).HasMaxLength(3); e.Property(x => x.TemplateKey).HasMaxLength(24);
            e.Property(x => x.TemplateVersion).HasMaxLength(80); e.Property(x => x.RenderVersion).HasMaxLength(80);
            e.Property(x => x.NetTotal).HasPrecision(12, 2); e.Property(x => x.TaxTotal).HasPrecision(12, 2); e.Property(x => x.GrossTotal).HasPrecision(12, 2); e.Property(x => x.PaidTotal).HasPrecision(12, 2);
            e.Property(x => x.SellerSnapshotJson).HasColumnType("jsonb"); e.Property(x => x.RecipientSnapshotJson).HasColumnType("jsonb"); e.Property(x => x.TaxProfileSnapshotJson).HasColumnType("jsonb");
            e.Property(x => x.RowVersion).HasDefaultValue(1L).IsConcurrencyToken();
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.WorkOrder).WithMany().HasForeignKey(x => new { x.TenantId, x.WorkOrderId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.FinalizedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceItem>(e =>
        {
            e.ToTable("invoice_items"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.InvoiceId, x.Id });
            e.Property(x => x.Quantity).HasPrecision(12, 3); e.Property(x => x.UnitPriceNet).HasPrecision(12, 2); e.Property(x => x.TaxRate).HasPrecision(5, 2);
            e.Property(x => x.TaxCategory).HasMaxLength(32); e.Property(x => x.TaxTreatment).HasMaxLength(32); e.Property(x => x.TaxReason).HasMaxLength(500);
            e.Property(x => x.DiscountKind).HasMaxLength(16); e.Property(x => x.DiscountValue).HasPrecision(12, 2); e.Property(x => x.DiscountAmount).HasPrecision(12, 2);
            e.Property(x => x.NetTotal).HasPrecision(12, 2); e.Property(x => x.TaxTotal).HasPrecision(12, 2); e.Property(x => x.GrossTotal).HasPrecision(12, 2);
            e.HasOne(x => x.Invoice).WithMany(x => x.Items).HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Payment>(e => { e.ToTable("payments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.InvoiceId, x.PaidOn }); e.Property(x => x.Amount).HasPrecision(12, 2); e.HasOne(x => x.Invoice).WithMany(x => x.Payments).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict); });

        modelBuilder.Entity<BillingProfile>(e =>
        {
            e.ToTable("billing_profiles"); e.HasKey(x => x.Id); e.HasIndex(x => x.TenantId).IsUnique();
            e.Property(x => x.SellerLegalName).HasMaxLength(240).IsRequired(); e.Property(x => x.Street).HasMaxLength(240).IsRequired();
            e.Property(x => x.PostalCode).HasMaxLength(24).IsRequired(); e.Property(x => x.City).HasMaxLength(160).IsRequired(); e.Property(x => x.CountryCode).HasMaxLength(2).IsRequired();
            e.Property(x => x.TaxNumber).HasMaxLength(80); e.Property(x => x.VatId).HasMaxLength(40); e.Property(x => x.TaxRegime).HasMaxLength(32).IsRequired();
            e.Property(x => x.BankName).HasMaxLength(120); e.Property(x => x.Iban).HasMaxLength(34); e.Property(x => x.Bic).HasMaxLength(11);
            e.Property(x => x.Phone).HasMaxLength(100); e.Property(x => x.Email).HasMaxLength(320); e.Property(x => x.Website).HasMaxLength(320);
            e.Property(x => x.TaxPolicyVersion).HasMaxLength(80).IsRequired(); e.Property(x => x.SmallBusinessWording).HasMaxLength(1000);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceTaxSummary>(e =>
        {
            e.ToTable("invoice_tax_summaries"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.InvoiceId, x.TaxCategory, x.TaxRate, x.TaxReason }).IsUnique();
            e.Property(x => x.TaxCategory).HasMaxLength(32).IsRequired(); e.Property(x => x.TaxRate).HasPrecision(5, 2); e.Property(x => x.TaxReason).HasMaxLength(500);
            e.Property(x => x.TaxableBasis).HasPrecision(12, 2); e.Property(x => x.DiscountAmount).HasPrecision(12, 2); e.Property(x => x.TaxAmount).HasPrecision(12, 2); e.Property(x => x.GrossAmount).HasPrecision(12, 2);
            e.HasOne(x => x.Invoice).WithMany(x => x.TaxSummaries).HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceArtifact>(e =>
        {
            e.ToTable("invoice_artifacts"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.InvoiceId, x.Format }).IsUnique();
            e.Property(x => x.Format).HasMaxLength(32).IsRequired(); e.Property(x => x.ArtifactBytes).HasColumnType("bytea").IsRequired(); e.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            e.Property(x => x.MimeType).HasMaxLength(120).IsRequired(); e.Property(x => x.GeneratorVersion).HasMaxLength(80).IsRequired(); e.Property(x => x.TemplateVersion).HasMaxLength(80);
            e.Property(x => x.ValidationStatus).HasMaxLength(24); e.Property(x => x.ValidatorVersion).HasMaxLength(80); e.Property(x => x.RulesetVersion).HasMaxLength(120);
            e.HasOne(x => x.Invoice).WithMany(x => x.Artifacts).HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceRelation>(e =>
        {
            e.ToTable("invoice_relations"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.SourceInvoiceId, x.TargetInvoiceId, x.RelationType }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.TargetInvoiceId, x.RelationType });
            e.Property(x => x.RelationType).HasMaxLength(24).IsRequired(); e.Property(x => x.Reason).HasMaxLength(1000);
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceInvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.TargetInvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceSettlement>(e =>
        {
            e.ToTable("invoice_settlements"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.FinalInvoiceId, x.AdvanceInvoiceId, x.TaxCategory, x.TaxRate, x.TaxReason }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.AdvanceInvoiceId });
            e.Property(x => x.TaxCategory).HasMaxLength(32).IsRequired(); e.Property(x => x.TaxRate).HasPrecision(5, 2); e.Property(x => x.TaxReason).HasMaxLength(500); e.Property(x => x.AllocatedAmount).HasPrecision(12, 2); e.Property(x => x.AllocatedTaxAmount).HasPrecision(12, 2);
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.FinalInvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.AdvanceInvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PaymentEvent>(e =>
        {
            e.ToTable("payment_events"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.TenantId, x.InvoiceId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.ReversesEventId }).IsUnique().HasFilter("\"ReversesEventId\" IS NOT NULL"); e.HasIndex(x => new { x.TenantId, x.InvoiceId, x.ReceivedAt, x.CreatedAt });
            e.Property(x => x.EventType).HasMaxLength(16).IsRequired(); e.Property(x => x.Amount).HasPrecision(12, 2); e.Property(x => x.Method).HasMaxLength(40).IsRequired();
            e.Property(x => x.ExternalReference).HasMaxLength(240); e.Property(x => x.Note).HasMaxLength(1000); e.Property(x => x.Reason).HasMaxLength(1000); e.Property(x => x.IdempotencyKey).HasMaxLength(200).IsRequired();
            e.HasOne(x => x.Invoice).WithMany(x => x.PaymentEvents).HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReversesEvent).WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId, x.ReversesEventId }).HasPrincipalKey(x => new { x.TenantId, x.InvoiceId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceAuditEvent>(e =>
        {
            e.ToTable("invoice_audit_events"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OccurredAt, x.Id }); e.HasIndex(x => new { x.TenantId, x.ResourceType, x.ResourceId, x.OccurredAt });
            e.Property(x => x.Action).HasMaxLength(80).IsRequired(); e.Property(x => x.ResourceType).HasMaxLength(40).IsRequired(); e.Property(x => x.BeforeHash).HasMaxLength(64); e.Property(x => x.AfterHash).HasMaxLength(64); e.Property(x => x.SafeDiffJson).HasColumnType("jsonb");
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict); e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InvoiceExportEvent>(e =>
        {
            e.ToTable("invoice_export_events"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OccurredAt, x.Id }); e.Property(x => x.Format).HasMaxLength(16).IsRequired(); e.Property(x => x.ContentSha256).HasMaxLength(64).IsRequired();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict); e.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BillingIdempotency>(e =>
        {
            e.ToTable("billing_idempotency"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.PrincipalId, x.Operation, x.IdempotencyKey }).IsUnique(); e.Property(x => x.Operation).HasMaxLength(120).IsRequired(); e.Property(x => x.IdempotencyKey).HasMaxLength(200).IsRequired(); e.Property(x => x.RequestSha256).HasMaxLength(64).IsRequired(); e.Property(x => x.ResponseJson).HasColumnType("jsonb").IsRequired();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Notification>(e => { e.ToTable("notifications"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.UserId, x.ReadAt, x.CreatedAt }); e.Property(x => x.Title).HasMaxLength(200).IsRequired(); e.Property(x => x.Message).HasMaxLength(2000).IsRequired(); e.Property(x => x.Link).HasMaxLength(500); });
        modelBuilder.Entity<WorkOrderApproval>(e => { e.ToTable("work_order_approvals"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.Status }); e.HasIndex(x => x.PublicToken).IsUnique(); e.HasOne(x => x.WorkOrder).WithMany(x => x.Approvals).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<WorkOrderActivity>(e => { e.ToTable("work_order_activities"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.CreatedAt }); e.HasOne(x => x.WorkOrder).WithMany(x => x.Activities).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<WorkOrderChecklistItem>(e => { e.ToTable("work_order_checklist_items"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.Status }); e.Property(x => x.Title).HasMaxLength(300).IsRequired(); e.Property(x => x.Category).HasMaxLength(100).IsRequired(); e.HasOne(x => x.WorkOrder).WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<VehicleReception>(e => { e.ToTable("vehicle_receptions"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId }).IsUnique(); e.HasOne(x => x.WorkOrder).WithOne(x => x.Reception).HasForeignKey<VehicleReception>(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<OperationAssignment>(e => { e.ToTable("operation_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OperationId, x.EmployeeId }).IsUnique(); });
        modelBuilder.Entity<WorkSession>(e => { e.ToTable("work_sessions"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status }); e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<WorkTask>(e => { e.ToTable("tasks"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.Status, x.DueAt }); e.HasOne(x => x.ServiceJob).WithMany(x => x.Tasks).HasForeignKey(x => new { x.TenantId, x.ServiceJobId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<TaskAssignment>(e => { e.ToTable("task_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.TaskId, x.EmployeeId }).IsUnique(); e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<Appointment>(e => { e.ToTable("appointments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.StartsAt, x.EndsAt }); });
        modelBuilder.Entity<WorkshopResource>(e => { e.ToTable("workshop_resources"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.LocationId, x.Name }).IsUnique(); e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict); e.Property(x => x.Name).HasMaxLength(160).IsRequired(); });
        modelBuilder.Entity<ResourceBooking>(e => { e.ToTable("resource_bookings"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.ResourceId, x.StartsAt, x.EndsAt }); e.HasOne(x => x.Resource).WithMany(x => x.Bookings).HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade); e.HasOne(x => x.WorkOrder).WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.SetNull); e.HasOne(x => x.Operation).WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.SetNull); e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.SetNull); e.Property(x => x.Title).HasMaxLength(200).IsRequired(); });
    }
}
