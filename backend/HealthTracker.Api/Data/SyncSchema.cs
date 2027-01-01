using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Data;

/// <summary>Adds what phone sync needs to an existing database (safe to run again).</summary>
public static class SyncSchema
{
    /// <summary>Creates the missing column, table and setting.</summary>
    public static async Task EnsureAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql())
            return;
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "CloudSync" boolean NOT NULL DEFAULT true;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "SessionsValidFrom" timestamp with time zone NULL;
            CREATE TABLE IF NOT EXISTS "SyncedOperations" (
                "UserId" uuid NOT NULL,
                "Id" uuid NOT NULL,
                "Status" integer NOT NULL,
                "Conflict" boolean NOT NULL,
                "Response" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_SyncedOperations" PRIMARY KEY ("UserId", "Id"));
            INSERT INTO "ServerSettings" ("Key", "Value", "UpdatedAt") VALUES ('sync.enabled', 'true', now()) ON CONFLICT ("Key") DO NOTHING;
            DELETE FROM "SyncedOperations" WHERE "CreatedAt" < now() - interval '400 days';
            """);
    }
}
