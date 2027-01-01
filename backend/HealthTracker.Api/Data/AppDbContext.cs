using HealthTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Data;
/// <summary>
/// EF Core context for the Tended database. Registered with <c>AddDbContextPool</c>, so it must stay
/// stateless beyond EF's own change tracking (no per-request fields).
/// </summary>
/// <param name="options">Options built by <see cref="DatabaseRegistration"/>.</param>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<DoseEvent> DoseEvents => Set<DoseEvent>();
    public DbSet<Family> Families => Set<Family>();
    public DbSet<FamilyMember> FamilyMembers => Set<FamilyMember>();
    public DbSet<FamilyInvite> FamilyInvites => Set<FamilyInvite>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();
    public DbSet<NotificationRuntimeConfig> NotificationRuntimeConfigs => Set<NotificationRuntimeConfig>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<ServerSetting> ServerSettings => Set<ServerSetting>();
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<FeatureFlag> FeatureFlags => Set<FeatureFlag>();
    public DbSet<UserFeatureOverride> UserFeatureOverrides => Set<UserFeatureOverride>();
    public DbSet<RefillLog> RefillLogs => Set<RefillLog>();
    public DbSet<AiScanLog> AiScanLogs => Set<AiScanLog>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrgMember> OrgMembers => Set<OrgMember>();
    public DbSet<PatientAssignment> PatientAssignments => Set<PatientAssignment>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<EmailCode> EmailCodes => Set<EmailCode>();
    public DbSet<SyncedOperation> SyncedOperations => Set<SyncedOperation>();

    /// <summary>Configures unique and lookup indexes.</summary>
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ServerSetting>().HasKey(x => x.Key);
        b.Entity<SyncedOperation>().HasKey(x => new { x.UserId, x.Id });
        b.Entity<MedicalRecord>().HasIndex(x => x.PatientId);
        b.Entity<AuditLog>().HasIndex(x => new { x.PatientId, x.At });
        b.Entity<AuditLog>().HasIndex(x => x.MedicineId);
        b.Entity<FeatureFlag>().HasKey(x => x.Key);
        b.Entity<UserFeatureOverride>().HasKey(x => new { x.UserId, x.Key });
        b.Entity<Patient>().HasIndex(x => x.LinkedUserId);
        b.Entity<RefillLog>().HasIndex(x => x.MedicineId);
        b.Entity<AiScanLog>().HasIndex(x => new { x.UserId, x.At });
        b.Entity<Medicine>().Property(x => x.StockQuantity).HasPrecision(12, 3);
        b.Entity<RefillLog>().Property(x => x.Quantity).HasPrecision(12, 3);
        b.Entity<RefillLog>().Property(x => x.StockAfter).HasPrecision(12, 3);
        b.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();
        b.Entity<AppUser>().HasIndex(x => x.GoogleSubject).IsUnique();
        b.Entity<EmailCode>().HasIndex(x => x.Email);
        // Two guesses at the same moment can't both count as one.
        b.Entity<EmailCode>().Property(x => x.Attempts).IsConcurrencyToken();
        b.Entity<Patient>().HasIndex(x => x.UserId);
        b.Entity<Medicine>().HasIndex(x => x.PatientId);
        b.Entity<DoseEvent>().HasIndex(x => new { x.PatientId, x.MedicineId, x.Date, x.Time }).IsUnique();
        b.Entity<FamilyMember>().HasIndex(x => new { x.FamilyId, x.UserId }).IsUnique();
        b.Entity<FamilyInvite>().HasIndex(x => new { x.FamilyId, x.InviteeUserId, x.Status });
        b.Entity<AppNotification>().HasIndex(x => new { x.UserId, x.IsRead });
        b.Entity<PushSubscription>().HasIndex(x => new { x.UserId, x.Endpoint }).IsUnique();
        b.Entity<NotificationDelivery>().HasIndex(x => new { x.DoseEventId, x.UserId, x.Type, x.ScheduledFor }).IsUnique();
        b.Entity<PasswordResetToken>().HasIndex(x => x.TokenHash).IsUnique();

        // Enterprise
        b.Entity<OrgMember>().HasIndex(x => new { x.OrganizationId, x.UserId }).IsUnique();
        b.Entity<OrgMember>().HasIndex(x => new { x.UserId, x.Status });
        b.Entity<PatientAssignment>().HasIndex(x => new { x.PatientId, x.UserId, x.RemovedAt });
        b.Entity<PatientAssignment>().HasIndex(x => new { x.UserId, x.RemovedAt });
        b.Entity<Patient>().HasIndex(x => x.OrganizationId);
        b.Entity<AuditLog>().HasIndex(x => new { x.OrganizationId, x.At });
        b.Entity<SupportTicket>().HasIndex(x => x.CreatedAt);

        // Hot paths (BE: indexing pass): today's doses per medicine, notification lists,
        // phone sign-in, history by entity.
        b.Entity<DoseEvent>().HasIndex(x => new { x.MedicineId, x.Date });
        b.Entity<DoseEvent>().HasIndex(x => new { x.PatientId, x.Date });
        b.Entity<DoseEvent>().HasIndex(x => x.RescheduledFromId);
        b.Entity<AppNotification>().HasIndex(x => new { x.UserId, x.CreatedAt });
        b.Entity<AppUser>().HasIndex(x => x.Phone);
        b.Entity<AuditLog>().HasIndex(x => x.EntityId);
        b.Entity<NotificationDelivery>().HasIndex(x => x.ScheduledFor);
    }
}
