using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Data;

/// <summary>
/// Idempotent schema upgrade for Enterprise (organisations, staff, assignments, support tickets)
/// and the indexing pass. Runs at startup after the base schema exists.
/// </summary>
public static class EnterpriseSchema
{
    /// <summary>Adds the Enterprise tables, columns and indexes when they're missing.</summary>
    /// <param name="db">Database context.</param>
    /// <param name="log">Optional logger.</param>
    public static async Task EnsureAsync(AppDbContext db, ILogger? log = null)
    {
        if (!db.Database.IsNpgsql())
            return;

        // Enterprise access goes to every account that exists when the column is first added
        // (the launch); accounts created afterwards keep the default (false).
        await db.Database.OpenConnectionAsync();
        bool hadFlag;
        try
        {
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                SELECT EXISTS (SELECT 1 FROM information_schema.columns
                               WHERE table_schema = 'public' AND table_name = 'Users' AND column_name = 'EnterpriseAccess');
                """;
            hadFlag = (bool)(await command.ExecuteScalarAsync())!;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "EnterpriseAccess" boolean NOT NULL DEFAULT false;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "MustSetPassword" boolean NOT NULL DEFAULT false;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "CreatedByOrganizationId" uuid NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "SetupCodeHash" text NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "SetupCodeExpiresAt" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "IndividualProfile" boolean NOT NULL DEFAULT false;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "FailedLoginCount" integer NOT NULL DEFAULT 0;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "LockedUntil" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "LastLoginAt" timestamp with time zone NULL;
            ALTER TABLE "Patients" ADD COLUMN IF NOT EXISTS "OrganizationId" uuid NULL;
            ALTER TABLE "Patients" ADD COLUMN IF NOT EXISTS "IsArchived" boolean NOT NULL DEFAULT false;
            ALTER TABLE "AuditLogs" ADD COLUMN IF NOT EXISTS "OrganizationId" uuid NULL;

            CREATE TABLE IF NOT EXISTS "Organizations" (
                "Id" uuid NOT NULL CONSTRAINT "PK_Organizations" PRIMARY KEY,
                "Name" text NOT NULL,
                "Kind" text NOT NULL,
                "Phone" text NOT NULL,
                "Email" text NOT NULL,
                "Address" text NOT NULL,
                "City" text NOT NULL,
                "State" text NOT NULL,
                "RegistrationNumber" text NOT NULL,
                "CreatedByUserId" uuid NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "IsDeleted" boolean NOT NULL,
                "DeletedAt" timestamp with time zone NULL);
            CREATE TABLE IF NOT EXISTS "OrgMembers" (
                "Id" uuid NOT NULL CONSTRAINT "PK_OrgMembers" PRIMARY KEY,
                "OrganizationId" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "Role" text NOT NULL,
                "Title" text NOT NULL,
                "Status" text NOT NULL,
                "AddedByUserId" uuid NOT NULL,
                "AddedAt" timestamp with time zone NOT NULL,
                "RemovedAt" timestamp with time zone NULL);
            CREATE TABLE IF NOT EXISTS "PatientAssignments" (
                "Id" uuid NOT NULL CONSTRAINT "PK_PatientAssignments" PRIMARY KEY,
                "OrganizationId" uuid NOT NULL,
                "PatientId" uuid NOT NULL,
                "UserId" uuid NOT NULL,
                "Role" text NOT NULL,
                "AssignedByUserId" uuid NOT NULL,
                "AssignedAt" timestamp with time zone NOT NULL,
                "RemovedAt" timestamp with time zone NULL);
            CREATE TABLE IF NOT EXISTS "SupportTickets" (
                "Id" uuid NOT NULL CONSTRAINT "PK_SupportTickets" PRIMARY KEY,
                "UserId" uuid NULL,
                "Email" text NOT NULL,
                "Name" text NOT NULL,
                "Subject" text NOT NULL,
                "Message" text NOT NULL,
                "ContextJson" text NOT NULL,
                "Status" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL);

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OrgMembers_OrganizationId_UserId" ON "OrgMembers" ("OrganizationId", "UserId");
            CREATE INDEX IF NOT EXISTS "IX_OrgMembers_UserId_Status" ON "OrgMembers" ("UserId", "Status");
            CREATE INDEX IF NOT EXISTS "IX_PatientAssignments_PatientId_UserId_RemovedAt" ON "PatientAssignments" ("PatientId", "UserId", "RemovedAt");
            CREATE INDEX IF NOT EXISTS "IX_PatientAssignments_UserId_RemovedAt" ON "PatientAssignments" ("UserId", "RemovedAt");
            CREATE INDEX IF NOT EXISTS "IX_Patients_OrganizationId" ON "Patients" ("OrganizationId");
            CREATE INDEX IF NOT EXISTS "IX_AuditLogs_OrganizationId_At" ON "AuditLogs" ("OrganizationId", "At");
            CREATE INDEX IF NOT EXISTS "IX_SupportTickets_CreatedAt" ON "SupportTickets" ("CreatedAt");

            -- Indexing pass for the busiest queries.
            CREATE INDEX IF NOT EXISTS "IX_DoseEvents_MedicineId_Date" ON "DoseEvents" ("MedicineId", "Date");
            CREATE INDEX IF NOT EXISTS "IX_DoseEvents_PatientId_Date" ON "DoseEvents" ("PatientId", "Date");
            CREATE INDEX IF NOT EXISTS "IX_DoseEvents_RescheduledFromId" ON "DoseEvents" ("RescheduledFromId") WHERE "RescheduledFromId" IS NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_Notifications_UserId_CreatedAt" ON "Notifications" ("UserId", "CreatedAt");
            CREATE INDEX IF NOT EXISTS "IX_Users_Phone" ON "Users" ("Phone");
            CREATE INDEX IF NOT EXISTS "IX_AuditLogs_EntityId" ON "AuditLogs" ("EntityId");
            CREATE INDEX IF NOT EXISTS "IX_NotificationDeliveries_ScheduledFor" ON "NotificationDeliveries" ("ScheduledFor");
            """);

        if (!hadFlag)
        {
            var granted = await db.Database.ExecuteSqlRawAsync("""UPDATE "Users" SET "EnterpriseAccess" = true WHERE NOT "IsDeleted";""");
            log?.LogInformation("Enterprise launched: {Count} existing accounts got Enterprise access", granted);
        }
    }
}
