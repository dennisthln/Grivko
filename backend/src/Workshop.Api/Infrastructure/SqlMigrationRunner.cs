using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Workshop.Api.Infrastructure;

public static class SqlMigrationRunner
{
    public static async Task ApplyAsync(WorkshopDbContext db, string migrationsPath, bool allowEnsureCreatedCompatibility, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(migrationsPath)) return;

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        await using var bootstrap = connection.CreateCommand();
        bootstrap.CommandText = "CREATE TABLE IF NOT EXISTS schema_migrations (version varchar(120) PRIMARY KEY, applied_at timestamptz NOT NULL);";
        await bootstrap.ExecuteNonQueryAsync(cancellationToken);

        var applied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var appliedCommand = connection.CreateCommand())
        {
            appliedCommand.CommandText = "SELECT version FROM schema_migrations";
            await using var reader = await appliedCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) applied.Add(reader.GetString(0));
        }

        // Development databases created by EF EnsureCreated already contain the
        // current schema, but do not have migration history. Baseline those
        // databases instead of replaying the legacy SQL migrations against
        // quoted EF column names (e.g. "TenantId" vs tenant_id).
        var ensureCreatedSchema = await HasEnsureCreatedSchemaAsync(connection, cancellationToken);
        if (ensureCreatedSchema)
        {
            if (!allowEnsureCreatedCompatibility)
                throw new InvalidOperationException("EnsureCreated compatibility migrations are restricted to development environments.");
            await ApplyEnsureCreatedCompatibilityAsync(connection, migrationsPath, cancellationToken);
        }

        if (applied.Count == 0 && ensureCreatedSchema)
        {
            foreach (var file in Directory.EnumerateFiles(migrationsPath, "*.sql").OrderBy(x => x, StringComparer.Ordinal))
            {
                await using var baselineCommand = connection.CreateCommand();
                baselineCommand.CommandText = "INSERT INTO schema_migrations (version, applied_at) VALUES (@version, now()) ON CONFLICT (version) DO NOTHING";
                var parameter = baselineCommand.CreateParameter();
                parameter.ParameterName = "version";
                parameter.Value = Path.GetFileNameWithoutExtension(file);
                baselineCommand.Parameters.Add(parameter);
                await baselineCommand.ExecuteNonQueryAsync(cancellationToken);
            }
            return;
        }

        foreach (var file in Directory.EnumerateFiles(migrationsPath, "*.sql").OrderBy(x => x, StringComparer.Ordinal))
        {
            var version = Path.GetFileNameWithoutExtension(file);
            // These feature migrations are applied only by the EnsureCreated
            // compatibility path in Development; release migration orchestration
            // handles them separately after explicit DBA review and approval.
            if (version.Equals("0031_invoice_controls", StringComparison.OrdinalIgnoreCase)
                || version.Equals("0032_letter_generator", StringComparison.OrdinalIgnoreCase)
                || version.Equals("0033_legacy_invoice_archive", StringComparison.OrdinalIgnoreCase)) continue;
            if (applied.Contains(version)) continue;
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = await File.ReadAllTextAsync(file, cancellationToken);
            await command.ExecuteNonQueryAsync(cancellationToken);
            command.CommandText = "INSERT INTO schema_migrations (version, applied_at) VALUES (@version, now())";
            var parameter = command.CreateParameter(); parameter.ParameterName = "version"; parameter.Value = version; command.Parameters.Add(parameter);
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private static async Task ApplyEnsureCreatedCompatibilityAsync(DbConnection connection, string migrationsPath, CancellationToken cancellationToken)
    {
        // EnsureCreated does not apply SQL migrations that were added after the
        // local database was first created. These migrations are idempotent and
        // safe to replay on every development startup.
        foreach (var fileName in new[] { "0011_vehicle_reception_details.sql", "0012_quality_checklists.sql", "0013_vehicle_reception_photos.sql", "0014_customer_approval_links.sql", "0015_part_reservations.sql", "0016_resource_booking_workflow.sql", "0017_time_clock_firmware.sql", "0018_offline_time_clock_sync.sql", "0019_rfid_live_assignment.sql", "0020_time_clock_provisioning.sql", "0021_attendance_provenance.sql", "0023_attendance_deletion.sql", "0024_leave_and_work_schedule.sql", "0025_leave_hours.sql", "0026_letters.sql", "0027_backfill_letter_documents.sql", "0028_document_import_metadata.sql", "0029_attendance_type.sql", "0030_invoice_expansion.sql", "0031_invoice_controls.sql", "0032_letter_generator.sql", "0033_legacy_invoice_archive.sql", "0034_workshop_branding.sql", "0035_offers.sql", "0036_service_jobs.sql" })
        {
            var file = Path.Combine(migrationsPath, fileName);
            if (!File.Exists(file)) continue;
            await using var command = connection.CreateCommand();
            command.CommandText = await File.ReadAllTextAsync(file, cancellationToken);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<bool> HasEnsureCreatedSchemaAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'tenants' AND column_name = 'Id')";
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }
}
