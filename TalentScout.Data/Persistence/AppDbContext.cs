using Microsoft.EntityFrameworkCore;
using TalentScout.Data.Entities;

namespace TalentScout.Data.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, WorkspaceScope scope) : DbContext(options)
{
    public WorkspaceScope Workspace => scope;
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();
    public DbSet<ApplicationSession> Sessions => Set<ApplicationSession>();
    public DbSet<SignInAttempt> SignInAttempts => Set<SignInAttempt>();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<IntegrationLogin> IntegrationLogins => Set<IntegrationLogin>();
    public DbSet<LinkedInConversation> LinkedInConversations => Set<LinkedInConversation>();
    public DbSet<LinkedInAccountRestriction> LinkedInAccountRestrictions => Set<LinkedInAccountRestriction>();
    public DbSet<LinkedInWebhookEvent> LinkedInWebhookEvents => Set<LinkedInWebhookEvent>();
    public DbSet<CandidateSearchBatch> SearchBatches => Set<CandidateSearchBatch>();
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<LinkedInLocationCache> LinkedInLocationCaches => Set<LinkedInLocationCache>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ApplicationUser>().HasIndex(x => x.LinkedInSubject).IsUnique();
        model.Entity<ApplicationUser>().Property(x => x.LinkedInSubject).HasMaxLength(255);
        model.Entity<ApplicationUser>().Property(x => x.Name).HasMaxLength(200);
        model.Entity<ApplicationUser>().Property(x => x.Email).HasMaxLength(320);
        model.Entity<ApplicationUser>().HasData(
            new ApplicationUser
            {
                Id = WorkspaceScope.LegacyOwner, LinkedInSubject = "legacy-api-key", Name = "Legacy workspace",
                CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
            });
        model.Entity<Campaign>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Candidate>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<IntegrationConnection>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<IntegrationLogin>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SignInAttempt>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<ApplicationSession>().Property(x => x.TokenHash).HasMaxLength(64);
        model.Entity<ApplicationSession>().HasIndex(x => x.TokenHash).IsUnique();
        model.Entity<ApplicationSession>().HasIndex(x => x.ExpiresAt);
        model.Entity<ApplicationSession>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SignInAttempt>().HasKey(x => x.StateHash);
        model.Entity<SignInAttempt>().Property(x => x.StateHash).HasMaxLength(64);
        model.Entity<SignInAttempt>().Property(x => x.NonceHash).HasMaxLength(64);
        model.Entity<SignInAttempt>().Property(x => x.CompletionCodeHash).HasMaxLength(64);
        model.Entity<SignInAttempt>().Property(x => x.ProofChallenge).HasMaxLength(43);
        model.Entity<SignInAttempt>().Property(x => x.ReturnUrl).HasMaxLength(200);
        model.Entity<SignInAttempt>().HasIndex(x => x.ExpiresAt);
        model.Entity<SignInAttempt>().HasIndex(x => x.CompletionCodeHash).IsUnique().HasFilter("\"CompletionCodeHash\" IS NOT NULL");
        model.Entity<Campaign>().HasQueryFilter(x => scope.IsSystem || x.OwnerId == scope.UserId);
        model.Entity<Campaign>().Property(x => x.OwnerId).HasDefaultValue(WorkspaceScope.LegacyOwner);
        model.Entity<Candidate>().Property(x => x.OwnerId).HasDefaultValue(WorkspaceScope.LegacyOwner);
        model.Entity<IntegrationConnection>().Property(x => x.OwnerId).HasDefaultValue(WorkspaceScope.LegacyOwner);
        model.Entity<IntegrationLogin>().Property(x => x.OwnerId).HasDefaultValue(WorkspaceScope.LegacyOwner);
        model.Entity<Candidate>().HasQueryFilter(x => scope.IsSystem || x.OwnerId == scope.UserId);
        model.Entity<IntegrationConnection>().HasQueryFilter(x => scope.IsSystem || x.OwnerId == scope.UserId);
        model.Entity<IntegrationLogin>().HasQueryFilter(x => scope.IsSystem || x.OwnerId == scope.UserId);
        model.Entity<Enrollment>().HasQueryFilter(x => scope.IsSystem || x.Campaign.OwnerId == scope.UserId);
        model.Entity<CandidateSearchBatch>().HasQueryFilter(x => scope.IsSystem || Campaigns.Any(c => c.Id == x.CampaignId && c.OwnerId == scope.UserId));
        model.Entity<AuditEvent>().HasQueryFilter(x => scope.IsSystem || Campaigns.Any(c => c.Id == x.CampaignId && c.OwnerId == scope.UserId));
        model.Entity<Message>().HasQueryFilter(x => scope.IsSystem || Enrollments.Any(e => e.Id == x.EnrollmentId && e.Campaign.OwnerId == scope.UserId));
        model.Entity<Interview>().HasQueryFilter(x => scope.IsSystem || Enrollments.Any(e => e.Id == x.EnrollmentId && e.Campaign.OwnerId == scope.UserId));
        model.Entity<LinkedInConversation>().HasQueryFilter(x => scope.IsSystem || Enrollments.Any(e => e.Id == x.EnrollmentId && e.Campaign.OwnerId == scope.UserId));
        model.Entity<LinkedInWebhookEvent>().HasQueryFilter(x => scope.IsSystem || IntegrationConnections.Any(c => c.Provider == IntegrationProvider.LinkedIn && c.ExternalId == x.AccountId && c.OwnerId == scope.UserId));
        model.Entity<LinkedInAccountRestriction>().HasQueryFilter(x => scope.IsSystem || IntegrationConnections.Any(c => c.Provider == IntegrationProvider.LinkedIn && c.ExternalId == x.AccountId && c.OwnerId == scope.UserId));
        model.Entity<Campaign>().HasIndex(x => new { x.OwnerId, x.CreatedAt });
        model.Entity<IntegrationConnection>().HasIndex(x => new { x.OwnerId, x.Provider });
        model.Entity<IntegrationConnection>().HasIndex(x => new { x.Provider, x.ExternalId }).IsUnique();
        model.Entity<IntegrationConnection>().Property(x => x.ExternalId).HasMaxLength(300);
        model.Entity<IntegrationConnection>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        model.Entity<IntegrationLogin>().HasKey(x => x.StateHash);
        model.Entity<IntegrationLogin>().Property(x => x.StateHash).HasMaxLength(64);
        model.Entity<IntegrationLogin>().HasIndex(x => x.ExpiresAt);
        model.Entity<IntegrationLogin>().Property(x => x.FailureReason).HasMaxLength(300);
        model.Entity<Campaign>().HasOne<IntegrationConnection>().WithMany().HasForeignKey(x => x.LinkedInConnectionId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Campaign>().HasOne<IntegrationConnection>().WithMany().HasForeignKey(x => x.CalendlyConnectionId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<LinkedInAccountRestriction>().HasKey(x => x.AccountId);
        model.Entity<LinkedInAccountRestriction>().Property(x => x.AccountId).HasMaxLength(100);
        model.Entity<LinkedInConversation>().HasIndex(x => x.EnrollmentId).IsUnique();
        model.Entity<LinkedInConversation>().HasIndex(x => new { x.AccountId, x.RecipientId }).IsUnique();
        model.Entity<LinkedInConversation>().HasIndex(x => new { x.AccountId, x.NextSynchronizationAt });
        model.Entity<LinkedInConversation>().HasIndex(x => new { x.AccountId, x.ChatId }).IsUnique().HasFilter("\"ChatId\" IS NOT NULL");
        model.Entity<LinkedInConversation>().HasOne<Enrollment>().WithOne(x => x.LinkedInConversation).HasForeignKey<LinkedInConversation>(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<LinkedInConversation>().Property(x => x.Version).IsConcurrencyToken();
        model.Entity<LinkedInConversation>().Property(x => x.ConnectionState).HasConversion<string>().HasMaxLength(20);
        model.Entity<LinkedInWebhookEvent>().HasIndex(x => new { x.AccountId, x.ExternalMessageId }).IsUnique();
        model.Entity<LinkedInWebhookEvent>().HasIndex(x => x.NextAttemptAt).HasFilter("\"ProcessedAt\" IS NULL").HasDatabaseName("IX_LinkedInWebhookEvents_Pending");
        model.Entity<LinkedInWebhookEvent>().HasIndex(x => x.ReceivedAt);
        model.Entity<CandidateSearchBatch>().HasIndex(x => new { x.CampaignId, x.CreatedAt });
        model.Entity<CandidateSearchBatch>().HasOne<Campaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Enrollment>().HasOne<CandidateSearchBatch>().WithMany().HasForeignKey(x => x.SearchBatchId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Enrollment>().HasIndex(x => new { x.CampaignId, x.ApprovalStatus, x.Status });
        model.Entity<Enrollment>().HasIndex(x => new { x.CampaignId, x.InvitationApprovalStatus, x.Status });
        model.Entity<Enrollment>().HasIndex(x => new { x.Status, x.NextContactAt });
        model.Entity<Enrollment>().HasIndex(x => x.InterviewBookingToken).IsUnique().HasFilter("\"InterviewBookingToken\" IS NOT NULL");
        model.Entity<Candidate>().HasIndex(x => new { x.OwnerId, x.ExternalId }).IsUnique();
        model.Entity<Candidate>().HasIndex(x => new { x.OwnerId, x.ProfileUrl }).IsUnique();
        model.Entity<Candidate>().HasIndex(x => new { x.OwnerId, x.CreatedAt });
        model.Entity<Candidate>().Property(x => x.ExternalId).HasMaxLength(300);
        model.Entity<Candidate>().Property(x => x.ProfileUrl).HasMaxLength(2000);
        model.Entity<Enrollment>().HasIndex(x => new { x.CampaignId, x.CandidateId }).IsUnique();
        model.Entity<Enrollment>().HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Enrollment>().HasOne(x => x.Candidate).WithMany().HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Message>().HasOne<Enrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Message>().HasIndex(x => x.ExternalId).IsUnique();
        model.Entity<Message>().HasIndex(x => new { x.EnrollmentId, x.CreatedAt, x.Id });
        model.Entity<Message>().HasIndex(x => new { x.EnrollmentId, x.Kind }).IsUnique().HasFilter("\"Kind\" IN (0, 1)");
        model.Entity<Interview>().HasOne<Enrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Interview>().HasIndex(x => new { x.Provider, x.ExternalBookingId }).IsUnique();
        model.Entity<Interview>().HasIndex(x => x.EnrollmentId).IsUnique();
        model.Entity<AuditEvent>().HasIndex(x => new { x.CampaignId, x.OccurredAt });
        model.Entity<AuditEvent>().HasIndex(x => new { x.EnrollmentId, x.OccurredAt });
        model.Entity<AuditEvent>().HasOne<Campaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Enrollment>().Property(x => x.Version).IsConcurrencyToken();
        model.Entity<Campaign>().Property(x => x.Version).IsConcurrencyToken();
        model.Entity<Message>().Property(x => x.Version).IsConcurrencyToken();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<IWorkspaceOwned>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Added && !scope.IsSystem)
                entry.Entity.OwnerId = scope.UserId ?? throw new InvalidOperationException("A workspace user is required.");

            if (!scope.IsSystem && entry.Entity.OwnerId != scope.UserId)
                throw new InvalidOperationException("Cannot write another user's workspace.");
        }

        foreach (var entry in ChangeTracker.Entries().Where(x => x.State == EntityState.Modified))
        {
            if (entry.Entity is Enrollment e)
                e.Version = Guid.NewGuid();
            if (entry.Entity is Campaign c)
                c.Version = Guid.NewGuid();
            if (entry.Entity is LinkedInConversation conversation)
                conversation.Version = Guid.NewGuid();
            if (entry.Entity is Message m)
                m.Version = Guid.NewGuid();
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}