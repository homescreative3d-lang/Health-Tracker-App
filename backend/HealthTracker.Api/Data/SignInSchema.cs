using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Data;

/// <summary>Idempotent schema upgrade for confirmed emails and Google sign-in. Runs at startup after the base schema exists.</summary>
public static class SignInSchema
{
    /// <summary>Adds the columns, table and indexes when they're missing.</summary>
    /// <param name="db">Database context.</param>
    public static async Task EnsureAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql())
            return;
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "EmailConfirmedAt" timestamp with time zone NULL;
            ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "GoogleSubject" text NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Users_GoogleSubject" ON "Users" ("GoogleSubject");
            CREATE TABLE IF NOT EXISTS "EmailCodes" (
                "Id" uuid NOT NULL CONSTRAINT "PK_EmailCodes" PRIMARY KEY,
                "Email" text NOT NULL,
                "CodeHash" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "SentAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "Attempts" integer NOT NULL,
                "Sends" integer NOT NULL,
                "UserId" uuid NULL,
                "DisplayName" text NOT NULL,
                "Phone" text NOT NULL,
                "TimeZoneId" text NULL,
                "PasswordHash" text NOT NULL,
                "GoogleSubject" text NULL);
            CREATE INDEX IF NOT EXISTS "IX_EmailCodes_Email" ON "EmailCodes" ("Email");
            """);
    }
}
