ALTER TABLE "Notifications" ADD COLUMN IF NOT EXISTS "IdempotencyKey" text;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_Notifications_IdempotencyKey"
    ON "Notifications" ("IdempotencyKey")
    WHERE "IdempotencyKey" IS NOT NULL;

-- Migrate the legacy .NET Key/Value switch table without losing its selected provider.
DO $migration$
BEGIN
    IF to_regclass('"NotificationRuntimeConfig"') IS NOT NULL
       AND EXISTS (
           SELECT 1 FROM information_schema.columns
           WHERE table_schema = 'public'
             AND table_name = 'NotificationRuntimeConfig'
             AND column_name = 'Key'
       )
       AND NOT EXISTS (
           SELECT 1 FROM information_schema.columns
           WHERE table_schema = 'public'
             AND table_name = 'NotificationRuntimeConfig'
             AND column_name = 'Id'
       )
       AND to_regclass('"NotificationRuntimeConfigLegacy"') IS NULL THEN
        ALTER TABLE "NotificationRuntimeConfig" RENAME TO "NotificationRuntimeConfigLegacy";
    END IF;
END
$migration$;

CREATE TABLE IF NOT EXISTS "NotificationRuntimeConfigLegacy" (
    "Key" text PRIMARY KEY,
    "Value" text NOT NULL
);

CREATE TABLE IF NOT EXISTS "NotificationRuntimeConfig" (
    "Id" integer PRIMARY KEY CHECK ("Id" = 1),
    "Enabled" boolean NOT NULL DEFAULT true,
    "ActiveProvider" text NOT NULL DEFAULT 'dotnet'
        CHECK ("ActiveProvider" IN ('dotnet', 'go')),
    "UpdatedAt" timestamptz NOT NULL DEFAULT now()
);
INSERT INTO "NotificationRuntimeConfig" ("Id", "Enabled", "ActiveProvider")
VALUES (
    1,
    true,
    COALESCE(
        (SELECT CASE WHEN "Value" = 'go' THEN 'go' ELSE 'dotnet' END
         FROM "NotificationRuntimeConfigLegacy"
         WHERE "Key" = 'NotificationSchedulerProvider'
         LIMIT 1),
        'dotnet'
    )
)
ON CONFLICT ("Id") DO NOTHING;

CREATE OR REPLACE FUNCTION "notify_notification_runtime_config_changed"()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_notify('notification_schedule_changed', 'runtime-config');
    RETURN NEW;
END;
$$;
DROP TRIGGER IF EXISTS "TR_NotificationRuntimeConfig_Changed" ON "NotificationRuntimeConfig";
CREATE TRIGGER "TR_NotificationRuntimeConfig_Changed"
AFTER UPDATE ON "NotificationRuntimeConfig"
FOR EACH ROW EXECUTE FUNCTION "notify_notification_runtime_config_changed"();

CREATE TABLE IF NOT EXISTS "NotificationOutbox" (
    "Id" uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    "EntityType" text NOT NULL,
    "EntityId" uuid NOT NULL,
    "Operation" text NOT NULL,
    "CreatedAt" timestamptz NOT NULL DEFAULT now(),
    "ProcessedAt" timestamptz
);
CREATE INDEX IF NOT EXISTS "IX_NotificationOutbox_Unprocessed"
    ON "NotificationOutbox" ("CreatedAt") WHERE "ProcessedAt" IS NULL;

CREATE TABLE IF NOT EXISTS "NotificationJobs" (
    "Id" uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    "DedupKey" text NOT NULL UNIQUE,
    "UserId" uuid NOT NULL,
    "DoseEventId" uuid,
    "MedicineId" uuid,
    "Type" text NOT NULL,
    "ScheduledFor" timestamptz NOT NULL,
    "NextAttemptAt" timestamptz NOT NULL,
    "Title" text NOT NULL,
    "Message" text NOT NULL,
    "DataJson" text NOT NULL DEFAULT '{}',
    "Status" text NOT NULL DEFAULT 'pending',
    "Attempts" integer NOT NULL DEFAULT 0,
    "LockedUntil" timestamptz,
    "LastError" text,
    "CreatedAt" timestamptz NOT NULL DEFAULT now(),
    "UpdatedAt" timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS "IX_NotificationJobs_Due"
    ON "NotificationJobs" ("Status", "NextAttemptAt");
CREATE INDEX IF NOT EXISTS "IX_NotificationJobs_ExpiredLocks"
    ON "NotificationJobs" ("Status", "LockedUntil");

CREATE OR REPLACE FUNCTION "enqueue_notification_schedule_change"()
RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    entity_id uuid;
BEGIN
    IF TG_OP = 'DELETE' THEN
        entity_id := OLD."Id";
    ELSE
        entity_id := NEW."Id";
    END IF;
    INSERT INTO "NotificationOutbox" ("EntityType", "EntityId", "Operation")
    VALUES (TG_TABLE_NAME, entity_id, TG_OP);
    PERFORM pg_notify('notification_schedule_changed', TG_TABLE_NAME);
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS "TR_Users_NotificationSchedule" ON "Users";
-- Only reminder-relevant columns: sign-ins update other columns (last login, failed
-- attempts) and must not trigger a full reschedule.
CREATE TRIGGER "TR_Users_NotificationSchedule"
AFTER INSERT OR DELETE OR UPDATE OF "TimeZoneId", "NotificationLeadMinutes", "NotificationRepeatMinutes", "FinalNotificationEnabled", "AlertMode", "IsDeleted" ON "Users"
FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();

DROP TRIGGER IF EXISTS "TR_Medicines_NotificationSchedule" ON "Medicines";
CREATE TRIGGER "TR_Medicines_NotificationSchedule"
AFTER INSERT OR UPDATE OR DELETE ON "Medicines"
FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();

DROP TRIGGER IF EXISTS "TR_FamilyMembers_NotificationSchedule" ON "FamilyMembers";
CREATE TRIGGER "TR_FamilyMembers_NotificationSchedule"
AFTER INSERT OR UPDATE OR DELETE ON "FamilyMembers"
FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();

-- Enterprise: reminders follow patient assignments and staff membership. The API creates
-- these tables, so the triggers are added only once they exist.
DO $enterprise$
BEGIN
    IF to_regclass('"PatientAssignments"') IS NOT NULL THEN
        DROP TRIGGER IF EXISTS "TR_PatientAssignments_NotificationSchedule" ON "PatientAssignments";
        CREATE TRIGGER "TR_PatientAssignments_NotificationSchedule"
        AFTER INSERT OR UPDATE OR DELETE ON "PatientAssignments"
        FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();
    END IF;
    IF to_regclass('"OrgMembers"') IS NOT NULL THEN
        DROP TRIGGER IF EXISTS "TR_OrgMembers_NotificationSchedule" ON "OrgMembers";
        CREATE TRIGGER "TR_OrgMembers_NotificationSchedule"
        AFTER INSERT OR UPDATE OR DELETE ON "OrgMembers"
        FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();
    END IF;
    DROP TRIGGER IF EXISTS "TR_Patients_NotificationSchedule" ON "Patients";
    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'Patients' AND column_name = 'IsArchived') THEN
        CREATE TRIGGER "TR_Patients_NotificationSchedule"
        AFTER UPDATE OF "LinkedUserId", "IsArchived", "OrganizationId" ON "Patients"
        FOR EACH ROW EXECUTE FUNCTION "enqueue_notification_schedule_change"();
    END IF;
END
$enterprise$;
