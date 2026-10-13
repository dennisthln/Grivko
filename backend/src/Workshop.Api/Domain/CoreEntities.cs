namespace Workshop.Api.Domain;

public enum EmploymentStatus { Active, Inactive, OnLeave }
public enum AttendanceStatus { Open, Closed }
public enum BreakStatus { Open, Closed }
public enum WorkOrderStatus { Draft, Scheduled, VehicleExpected, VehicleReceived, WaitingForDiagnosis, WaitingForCustomerApproval, WaitingForParts, ReadyForWork, InProgress, QualityControl, ReadyForPickup, Completed, Cancelled }
public enum WorkOrderPriority { Low, Normal, High, Urgent }
public enum OperationStatus { Planned, InProgress, Paused, Completed, Cancelled }
public enum WorkSessionStatus { Active, Paused, Completed, Corrected }
public enum TaskStatus { Open, Planned, InProgress, Blocked, Completed, Cancelled }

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
    public string? DeviceTimestamp { get; set; }
    public string? CorrectionReason { get; set; }
    public Employee? Employee { get; set; }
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
    public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Normal;
    public DateTimeOffset? DueAt { get; set; }
    public int EstimatedMinutes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public ICollection<TaskAssignment> Assignments { get; set; } = [];
}

public sealed class TaskAssignment : TenantEntity
{
    public Guid TaskId { get; set; }
    public Guid EmployeeId { get; set; }
    public WorkTask? Task { get; set; }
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

