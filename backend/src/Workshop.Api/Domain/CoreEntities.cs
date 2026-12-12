namespace Workshop.Api.Domain;

public enum EmploymentStatus { Active, Inactive, OnLeave }
public enum AttendanceStatus { Open, Closed }
public enum AttendanceType { Regular, Uebl }
public enum BreakStatus { Open, Closed }
public enum AttendanceAdjustmentStatus { Pending, Approved, Rejected }
public enum TimeClockSyncStatus { Accepted, Duplicate, Rejected, Conflict, Resolved }
public enum WorkOrderStatus { Draft, Scheduled, VehicleExpected, VehicleReceived, WaitingForDiagnosis, WaitingForCustomerApproval, WaitingForParts, ReadyForWork, InProgress, QualityControl, ReadyForPickup, Completed, Cancelled }
public enum WorkOrderPriority { Low, Normal, High, Urgent }
public enum WorkPriority { Low, Normal, High, Urgent }
public enum ServiceJobStatus { Draft, Planned, InProgress, Completed, Cancelled }
public enum OperationStatus { Planned, InProgress, Paused, Completed, Cancelled }
public enum WorkSessionStatus { Active, Paused, Completed, Corrected }
public enum TaskStatus { Open, Planned, InProgress, Blocked, Completed, Cancelled }
public enum WorkOrderLineType { Labor, Part, ExternalService, Material, Other }
public enum ApprovalStatus { Pending, Approved, Rejected }
public enum StockMovementType { Receipt, Issue, Adjustment, Return }
public enum PartReservationStatus { Reserved, Fulfilled, Released, Shortage }
public enum InvoiceStatus { Draft, Finalized, Cancelled, VoidByCorrection }
public enum PaymentStatus { Unpaid, PartiallyPaid, Paid }
public enum InvoiceItemType { Labor, Part, ExternalService, Material, Other }
public enum NotificationType { WorkOrder, Task, Attendance, Invoice, System }
public enum ChecklistItemStatus { Open, Completed, Skipped }
public enum RfidAssignmentStatus { Waiting, Assigned, Expired, Cancelled }
public enum TimeClockDeviceStatus { Pending, Active, Disabled }
public enum WorkScheduleType { Daily, Weekly, Monthly }
public enum LeaveRequestStatus { Pending, Approved, Rejected, Cancelled }
public enum LeaveType { Vacation, Sick, Other }

public abstract class TenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Employee : TenantEntity
{
    public Guid UserId { get; set; }
    public Guid? LocationId { get; set; }
    public required string EmployeeNumber { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public string? Phone { get; set; }
    public string? JobTitle { get; set; }
    public EmploymentStatus Status { get; set; } = EmploymentStatus.Active;
    public DateOnly EmploymentStartDate { get; set; }
    public DateOnly? EmploymentEndDate { get; set; }
    public decimal WeeklyTargetHours { get; set; } = 40;
    public WorkScheduleType WorkScheduleType { get; set; } = WorkScheduleType.Weekly;
    public decimal WorkScheduleHours { get; set; } = 40;
    public int WorkingDaysMask { get; set; } = 31;
    public string? Qualifications { get; set; }
    public string? InternalNotes { get; set; }
    public Location? Location { get; set; }
}

public sealed class AttendanceEntry : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Open;
    public AttendanceType Type { get; set; } = AttendanceType.Regular;
    public string? DeviceTimestamp { get; set; }
    public Guid? TimeClockDeviceId { get; set; }
    public string? Source { get; set; }
    public string? CorrectionReason { get; set; }
    public bool IsDeleted { get; set; }
    public Employee? Employee { get; set; }
    public TimeClockDevice? TimeClockDevice { get; set; }
    public ICollection<BreakEntry> Breaks { get; set; } = [];
}

public sealed class BreakEntry : TenantEntity
{
    public Guid AttendanceEntryId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public BreakStatus Status { get; set; } = BreakStatus.Open;
    public AttendanceEntry? AttendanceEntry { get; set; }
}

public sealed class LeaveRequest : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public LeaveType Type { get; set; } = LeaveType.Vacation;
    public decimal? HoursPerDay { get; set; }
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;
    public string? Note { get; set; }
    public Guid RequestedByUserId { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewComment { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class AttendanceAdjustment : TenantEntity
{
    public Guid AttendanceEntryId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string RequiredReason { get; set; } = "";
    public string RequestedValues { get; set; } = "{}";
    public AttendanceAdjustmentStatus Status { get; set; } = AttendanceAdjustmentStatus.Pending;
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public AttendanceEntry? AttendanceEntry { get; set; }
}

public sealed class TimeClockDevice : TenantEntity
{
    public required string Name { get; set; }
    public required string ApiKeyHash { get; set; }
    public required string HardwareId { get; set; }
    public string? DeviceTokenHash { get; set; }
    public TimeClockDeviceStatus DeviceStatus { get; set; } = TimeClockDeviceStatus.Pending;
    public Guid? LocationId { get; set; }
    public string? DeviceId { get; set; }
    public string DeviceType { get; set; } = "ESP32";
    public string? HardwareRevision { get; set; }
    public string FirmwareVersion { get; set; } = "0.0.0";
    public DateTimeOffset? LastSeenAt { get; set; }
    public string? UpdateStatus { get; set; }
    public string? LastUpdateError { get; set; }
    public long? LastProcessedSequence { get; set; }
    public long OfflineSnapshotVersion { get; set; }
    public string? OfflineSnapshotHash { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class TimeClockProvisioningAudit : TenantEntity
{
    public required string HardwareIdHash { get; set; }
    public required string Action { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? DeviceId { get; set; }
    public string? Outcome { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class EmployeeRfidCard : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public required string CardKeyHash { get; set; }
    public string? CardKeyCiphertext { get; set; }
    public string? Label { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RfidAssignmentSession : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public Guid TimeClockDeviceId { get; set; }
    public RfidAssignmentStatus Status { get; set; } = RfidAssignmentStatus.Waiting;
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid InitiatedByUserId { get; set; }
    public Guid? CompletedByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? Outcome { get; set; }
    public string? CardKeyHash { get; set; }
}

public sealed class RfidAssignmentScanReceipt : TenantEntity
{
    public Guid? RfidAssignmentSessionId { get; set; }
    public Guid TimeClockDeviceId { get; set; }
    public required string ScanId { get; set; }
    public required string CardKeyHash { get; set; }
    public required string Result { get; set; }
    public string? Reason { get; set; }
    public string? EmployeeName { get; set; }
}

public sealed class RfidAssignmentAudit : TenantEntity
{
    public Guid? SessionId { get; set; }
    public Guid TimeClockDeviceId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = "";
    public string? CardKeyHash { get; set; }
    public string? Outcome { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class TimeClockSyncEvent : TenantEntity
{
    public required string EventId { get; set; }
    public required string DeviceId { get; set; }
    public long Sequence { get; set; }
    public required string CardKeyHash { get; set; }
    public required string Action { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public TimeClockSyncStatus Status { get; set; }
    public string? ReasonCode { get; set; }
    public string? Message { get; set; }
    public string? ServerStatus { get; set; }
    public string OriginalPayload { get; set; } = "{}";
    public Guid? EmployeeId { get; set; }
    public Guid? AttendanceEntryId { get; set; }
    public bool IsBlocking { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public Guid? ResolvedByUserId { get; set; }
}

public sealed class TimeClockSnapshotCard : TenantEntity
{
    public Guid TimeClockDeviceId { get; set; }
    public required string CardKeyHash { get; set; }
    public required string CardKeyCiphertext { get; set; }
}

public sealed class TimeClockFirmware : TenantEntity
{
    public required string Version { get; set; }
    public required string DeviceType { get; set; }
    public string? HardwareRevision { get; set; }
    public required string FilePath { get; set; }
    public long FileSize { get; set; }
    public required string Sha256 { get; set; }
    public string? ReleaseNotes { get; set; }
    public bool IsActive { get; set; }
    public bool IsPublished { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? Signature { get; set; }
    public string? SignatureAlgorithm { get; set; }
    public string? SigningKeyId { get; set; }
}

public sealed class Customer : TenantEntity
{
    public required string CustomerNumber { get; set; }
    public required string CustomerType { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? CompanyName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? MobilePhone { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? VatId { get; set; }
    public string? InternalNotes { get; set; }
    public bool IsArchived { get; set; }
    public ICollection<VehicleOwnership> VehicleOwnerships { get; set; } = [];
    public ICollection<CustomerContact> Contacts { get; set; } = [];
}

public sealed class CustomerContact : TenantEntity
{
    public Guid CustomerId { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public string? Role { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? MobilePhone { get; set; }
    public bool IsPrimary { get; set; }
    public string? Notes { get; set; }
    public Customer? Customer { get; set; }
}

public sealed class Vehicle : TenantEntity
{
    public required string VehicleType { get; set; }
    public string? LicensePlate { get; set; }
    public string? Vin { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? Variant { get; set; }
    public int? ProductionYear { get; set; }
    public DateOnly? FirstRegistrationDate { get; set; }
    public string? EngineDesignation { get; set; }
    public string? FuelType { get; set; }
    public string? Transmission { get; set; }
    public int? Mileage { get; set; }
    public string? Color { get; set; }
    public DateOnly? NextInspectionDate { get; set; }
    public string? ServiceInterval { get; set; }
    public string? Notes { get; set; }
    public bool IsArchived { get; set; }
    public ICollection<VehicleOwnership> Ownerships { get; set; } = [];
}

public sealed class VehicleOwnership : TenantEntity
{
    public Guid VehicleId { get; set; }
    public Guid CustomerId { get; set; }
    public DateOnly StartedOn { get; set; }
    public DateOnly? EndedOn { get; set; }
    public Vehicle? Vehicle { get; set; }
    public Customer? Customer { get; set; }
}

public sealed class ServiceSite : TenantEntity
{
    public Guid CustomerId { get; set; }
    public required string Name { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? AccessNotes { get; set; }
    public bool IsActive { get; set; } = true;
    public Customer? Customer { get; set; }
    public ICollection<ServiceJob> Jobs { get; set; } = [];
}

public sealed class ServiceJob : TenantEntity
{
    public Guid CustomerId { get; set; }
    public Guid ServiceSiteId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public ServiceJobStatus Status { get; set; } = ServiceJobStatus.Draft;
    public WorkPriority Priority { get; set; } = WorkPriority.Normal;
    public DateTimeOffset? ScheduledStart { get; set; }
    public DateTimeOffset? ScheduledEnd { get; set; }
    public int EstimatedMinutes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Customer? Customer { get; set; }
    public ServiceSite? ServiceSite { get; set; }
    public ICollection<ServiceJobAssignment> Assignments { get; set; } = [];
    public ICollection<WorkTask> Tasks { get; set; } = [];
}

public sealed class ServiceJobAssignment : TenantEntity
{
    public Guid ServiceJobId { get; set; }
    public Guid EmployeeId { get; set; }
    public ServiceJob? ServiceJob { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class WorkOrder : TenantEntity
{
    public required string OrderNumber { get; set; }
    public Guid LocationId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid VehicleId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public string? CustomerComplaint { get; set; }
    public string? Diagnosis { get; set; }
    public string? InternalNotes { get; set; }
    public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Normal;
    public WorkOrderStatus Status { get; set; } = WorkOrderStatus.Draft;
    public DateTimeOffset? ScheduledStart { get; set; }
    public DateTimeOffset? ScheduledCompletion { get; set; }
    public DateTimeOffset? ActualStart { get; set; }
    public DateTimeOffset? ActualCompletion { get; set; }
    public Guid CreatedByUserId { get; set; }
    public int EstimatedMinutes { get; set; }
    public Location? Location { get; set; }
    public Customer? Customer { get; set; }
    public Vehicle? Vehicle { get; set; }
    public ICollection<WorkOrderAssignment> Assignments { get; set; } = [];
    public ICollection<WorkOrderOperation> Operations { get; set; } = [];
    public ICollection<WorkOrderLineItem> LineItems { get; set; } = [];
    public ICollection<WorkOrderActivity> Activities { get; set; } = [];
    public ICollection<WorkOrderApproval> Approvals { get; set; } = [];
    public VehicleReception? Reception { get; set; }
}

public sealed class WorkOrderAssignment : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public Guid EmployeeId { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class WorkOrderOperation : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public int EstimatedMinutes { get; set; }
    public OperationStatus Status { get; set; } = OperationStatus.Planned;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? InternalNotes { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public ICollection<OperationAssignment> Assignments { get; set; } = [];
}

public sealed class WorkOrderLineItem : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public Guid? ProductId { get; set; }
    public WorkOrderLineType LineType { get; set; } = WorkOrderLineType.Labor;
    public required string Description { get; set; }
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "Stk.";
    public decimal UnitPriceNet { get; set; }
    public decimal TaxRate { get; set; } = 19;
    public bool RequiresApproval { get; set; }
    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Approved;
    public WorkOrder? WorkOrder { get; set; }
    public Product? Product { get; set; }
}

public sealed class Supplier : TenantEntity
{
    public required string Name { get; set; }
    public string? SupplierNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Street { get; set; }
    public string? PostalCode { get; set; }
    public string? City { get; set; }
    public string? VatId { get; set; }
    public bool IsArchived { get; set; }
    public ICollection<Product> Products { get; set; } = [];
}

public sealed class Product : TenantEntity
{
    public required string PartNumber { get; set; }
    public string? SupplierPartNumber { get; set; }
    public string? Barcode { get; set; }
    public required string Name { get; set; }
    public string? Category { get; set; }
    public string Unit { get; set; } = "Stk.";
    public decimal MinimumStock { get; set; }
    public decimal PurchasePriceNet { get; set; }
    public decimal SalesPriceNet { get; set; }
    public decimal TaxRate { get; set; } = 19;
    public Guid? SupplierId { get; set; }
    public bool IsActive { get; set; } = true;
    public Supplier? Supplier { get; set; }
    public ICollection<InventoryStock> Stocks { get; set; } = [];
}

public sealed class InventoryStock : TenantEntity
{
    public Guid ProductId { get; set; }
    public Guid LocationId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReservedQuantity { get; set; }
    public Product? Product { get; set; }
    public Location? Location { get; set; }
}

public sealed class PartReservation : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid LocationId { get; set; }
    public decimal Quantity { get; set; }
    public PartReservationStatus Status { get; set; } = PartReservationStatus.Reserved;
    public Guid? ShortageTaskId { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public Product? Product { get; set; }
    public Location? Location { get; set; }
    public WorkTask? ShortageTask { get; set; }
}

public sealed class StockMovement : TenantEntity
{
    public Guid ProductId { get; set; }
    public Guid LocationId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public StockMovementType MovementType { get; set; }
    public decimal Quantity { get; set; }
    public decimal? UnitPriceNet { get; set; }
    public string? Reference { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Product? Product { get; set; }
    public Location? Location { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public sealed class Invoice : TenantEntity
{
    public string? InvoiceNumber { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;
    public string? Kind { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly? ServiceDate { get; set; }
    public DateOnly? ServicePeriodStart { get; set; }
    public DateOnly? ServicePeriodEnd { get; set; }
    public string? Currency { get; set; }
    public DateTimeOffset? FinalizedAt { get; set; }
    public Guid? FinalizedByUserId { get; set; }
    public decimal NetTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal GrossTotal { get; set; }
    public decimal PaidTotal { get; set; }
    public string? Notes { get; set; }
    public string? SellerSnapshotJson { get; set; }
    public string? RecipientSnapshotJson { get; set; }
    public string? TaxProfileSnapshotJson { get; set; }
    public string? TemplateKey { get; set; }
    public string? TemplateVersion { get; set; }
    public string? RenderVersion { get; set; }
    public long RowVersion { get; set; } = 1;
    public Customer? Customer { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public ICollection<InvoiceItem> Items { get; set; } = [];
    public ICollection<Payment> Payments { get; set; } = [];
    public ICollection<InvoiceTaxSummary> TaxSummaries { get; set; } = [];
    public ICollection<InvoiceArtifact> Artifacts { get; set; } = [];
    public ICollection<PaymentEvent> PaymentEvents { get; set; } = [];
}

public sealed class InvoiceItem : TenantEntity
{
    public Guid InvoiceId { get; set; }
    public InvoiceItemType ItemType { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "Stk.";
    public decimal UnitPriceNet { get; set; }
    public decimal? TaxRate { get; set; }
    public string? TaxCategory { get; set; }
    public string? TaxTreatment { get; set; }
    public string? TaxReason { get; set; }
    public string? DiscountKind { get; set; }
    public decimal? DiscountValue { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal NetTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal GrossTotal { get; set; }
    public Invoice? Invoice { get; set; }
}

public sealed class Payment : TenantEntity
{
    public Guid InvoiceId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    public string Method { get; set; } = "Überweisung";
    public string? Reference { get; set; }
    public Invoice? Invoice { get; set; }
}

public sealed class Notification : TenantEntity
{
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public required string Title { get; set; }
    public required string Message { get; set; }
    public string? Link { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class WorkOrderApproval : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;
    public string? RequestedItems { get; set; }
    public string? Comment { get; set; }
    public Guid? RespondedByUserId { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public string? PublicToken { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public sealed class WorkOrderActivity : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public required string ActivityType { get; set; }
    public required string Message { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public sealed class WorkOrderChecklistItem : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public required string Title { get; set; }
    public string Category { get; set; } = "Qualitätskontrolle";
    public bool IsRequired { get; set; } = true;
    public ChecklistItemStatus Status { get; set; } = ChecklistItemStatus.Open;
    public Guid? CompletedByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? Notes { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public sealed class VehicleReception : TenantEntity
{
    public Guid WorkOrderId { get; set; }
    public DateTimeOffset? CheckedInAt { get; set; }
    public DateTimeOffset? CheckedOutAt { get; set; }
    public int? MileageIn { get; set; }
    public int? MileageOut { get; set; }
    public decimal? FuelOrBatteryLevel { get; set; }
    public string? ExistingDamage { get; set; }
    public string? KeysAndAccessories { get; set; }
    public string? CustomerComplaint { get; set; }
    public string? HandoverNotes { get; set; }
    public string? CustomerSignature { get; set; }
    public string? PhotosJson { get; set; }
    public string? ChecklistJson { get; set; }
    public string? TestDriveNotes { get; set; }
    public string? FinalCondition { get; set; }
    public WorkOrder? WorkOrder { get; set; }
}

public sealed class OperationAssignment : TenantEntity
{
    public Guid OperationId { get; set; }
    public Guid EmployeeId { get; set; }
    public WorkOrderOperation? Operation { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class WorkSession : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? OperationId { get; set; }
    public Guid? TaskId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset? PausedAt { get; set; }
    public int AccumulatedSeconds { get; set; }
    public WorkSessionStatus Status { get; set; } = WorkSessionStatus.Active;
    public bool Billable { get; set; }
    public string? Description { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class WorkTask : TenantEntity
{
    public required string Title { get; set; }
    public string? Description { get; set; }
    public TaskStatus Status { get; set; } = TaskStatus.Open;
    public WorkPriority Priority { get; set; } = WorkPriority.Normal;
    public DateTimeOffset? DueAt { get; set; }
    public int EstimatedMinutes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? ServiceJobId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public ICollection<TaskAssignment> Assignments { get; set; } = [];
    public ServiceJob? ServiceJob { get; set; }
}

public sealed class TaskAssignment : TenantEntity
{
    public Guid TaskId { get; set; }
    public Guid EmployeeId { get; set; }
    public WorkTask? Task { get; set; }
    public Employee? Employee { get; set; }
}

public sealed class Appointment : TenantEntity
{
    public Guid LocationId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? EmployeeId { get; set; }
    public required string EventType { get; set; }
    public required string Title { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? Description { get; set; }
    public bool IsCancelled { get; set; }
}

public enum WorkshopResourceType { WorkBay, Lift, DiagnosticEquipment, Tool, Other }
public enum ResourceBookingStatus { Planned, Active, Completed, Cancelled }

public sealed class WorkshopResource : TenantEntity
{
    public Guid LocationId { get; set; }
    public required string Name { get; set; }
    public WorkshopResourceType ResourceType { get; set; } = WorkshopResourceType.Other;
    public string? Description { get; set; }
    public bool IsExclusive { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public Location? Location { get; set; }
    public ICollection<ResourceBooking> Bookings { get; set; } = [];
}

public sealed class ResourceBooking : TenantEntity
{
    public Guid ResourceId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? OperationId { get; set; }
    public Guid? EmployeeId { get; set; }
    public required string Title { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public ResourceBookingStatus Status { get; set; } = ResourceBookingStatus.Planned;
    public WorkshopResource? Resource { get; set; }
    public WorkOrder? WorkOrder { get; set; }
    public WorkOrderOperation? Operation { get; set; }
    public Employee? Employee { get; set; }
}
