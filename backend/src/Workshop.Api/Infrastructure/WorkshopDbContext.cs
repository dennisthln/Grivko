using Microsoft.EntityFrameworkCore;
using Workshop.Api.Domain;

namespace Workshop.Api.Infrastructure;

public sealed class WorkshopDbContext(DbContextOptions<WorkshopDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AttendanceEntry> AttendanceEntries => Set<AttendanceEntry>();
    public DbSet<BreakEntry> BreakEntries => Set<BreakEntry>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleOwnership> VehicleOwnerships => Set<VehicleOwnership>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderAssignment> WorkOrderAssignments => Set<WorkOrderAssignment>();
    public DbSet<WorkOrderOperation> WorkOrderOperations => Set<WorkOrderOperation>();
    public DbSet<OperationAssignment> OperationAssignments => Set<OperationAssignment>();
    public DbSet<WorkSession> WorkSessions => Set<WorkSession>();
    public DbSet<WorkTask> Tasks => Set<WorkTask>();
    public DbSet<TaskAssignment> TaskAssignments => Set<TaskAssignment>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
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
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });
        modelBuilder.Entity<Membership>(e =>
        {
            e.ToTable("memberships");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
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

        modelBuilder.Entity<Employee>(e =>
        {
            e.ToTable("employees"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeNumber }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.LastName, x.FirstName }); e.Property(x => x.WeeklyTargetHours).HasPrecision(5, 2);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<AttendanceEntry>(e =>
        {
            e.ToTable("attendance_entries"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status });
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BreakEntry>(e =>
        {
            e.ToTable("break_entries"); e.HasKey(x => x.Id); e.HasOne(x => x.AttendanceEntry).WithMany(x => x.Breaks).HasForeignKey(x => x.AttendanceEntryId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Customer>(e =>
        {
            e.ToTable("customers"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.CustomerNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.LastName, x.CompanyName });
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
        modelBuilder.Entity<WorkOrder>(e =>
        {
            e.ToTable("work_orders"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OrderNumber }).IsUnique(); e.HasIndex(x => new { x.TenantId, x.Status, x.ScheduledStart });
            e.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<WorkOrderAssignment>(e => { e.ToTable("work_order_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.WorkOrderId, x.EmployeeId }).IsUnique(); });
        modelBuilder.Entity<WorkOrderOperation>(e => { e.ToTable("work_order_operations"); e.HasKey(x => x.Id); e.HasOne(x => x.WorkOrder).WithMany(x => x.Operations).HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade); });
        modelBuilder.Entity<OperationAssignment>(e => { e.ToTable("operation_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.OperationId, x.EmployeeId }).IsUnique(); });
        modelBuilder.Entity<WorkSession>(e => { e.ToTable("work_sessions"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Status }); e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict); });
        modelBuilder.Entity<WorkTask>(e => { e.ToTable("tasks"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.Status, x.DueAt }); });
        modelBuilder.Entity<TaskAssignment>(e => { e.ToTable("task_assignments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.TaskId, x.EmployeeId }).IsUnique(); });
        modelBuilder.Entity<Appointment>(e => { e.ToTable("appointments"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.TenantId, x.StartsAt, x.EndsAt }); });
    }
}
