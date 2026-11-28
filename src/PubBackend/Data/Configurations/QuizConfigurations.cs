using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

public class QuizConfiguration : IEntityTypeConfiguration<Quiz>
{
    public void Configure(EntityTypeBuilder<Quiz> b)
    {
        b.ToTable("quiz");

        b.Property(x => x.Name).HasColumnType("citext");
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.Property(x => x.Rating).HasDefaultValue(1000);
        b.HasAuditColumns();

        b.HasOne(x => x.Organization)
            .WithMany(x => x.Quizzes)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        // what hosts and invitations point at, so they stay inside the quiz's organization
        b.HasAlternateKey(x => new { x.Id, x.OrganizationId });

        // names are unique per organization; the index also serves the organization's quiz list
        b.HasIndex(x => new { x.OrganizationId, x.Name }).IsUnique().HasFilter("deleted_at IS NULL");
    }
}

public class QuizCategoryConfiguration : IEntityTypeConfiguration<QuizCategory>
{
    public void Configure(EntityTypeBuilder<QuizCategory> b)
    {
        b.ToTable("quiz_category");

        b.Property(x => x.Name).HasColumnType("citext");
        b.HasAuditColumns();

        b.HasOne(x => x.Parent)
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        // NULLS NOT DISTINCT: two top level categories can not share a name either
        b.HasIndex(x => new { x.ParentId, x.Name }).IsUnique().AreNullsDistinct(false).HasFilter("deleted_at IS NULL");
    }
}

public class QuizCategoryLinkConfiguration : IEntityTypeConfiguration<QuizCategoryLink>
{
    public void Configure(EntityTypeBuilder<QuizCategoryLink> b)
    {
        b.ToTable("quiz_category_link");
        b.HasAuditColumns();

        b.HasOne(x => x.Quiz).WithMany(x => x.Categories).HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.ClientNoAction);
        b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.ClientNoAction);

        b.HasIndex(x => new { x.QuizId, x.CategoryId }).IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => x.CategoryId);
    }
}

public class QuizLocationConfiguration : IEntityTypeConfiguration<QuizLocation>
{
    public void Configure(EntityTypeBuilder<QuizLocation> b)
    {
        b.ToTable("quiz_location");
        b.HasAuditColumns();

        b.HasOne(x => x.Quiz).WithMany(x => x.Locations).HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.ClientNoAction);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.ClientNoAction);

        b.HasIndex(x => new { x.QuizId, x.LocationId }).IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => x.LocationId);
    }
}

public class QuizHostConfiguration : IEntityTypeConfiguration<QuizHost>
{
    public void Configure(EntityTypeBuilder<QuizHost> b)
    {
        b.ToTable("quiz_host");
        b.HasAuditColumns();

        b.HasOne(x => x.Quiz)
            .WithMany(x => x.Hosts)
            .HasForeignKey(x => new { x.QuizId, x.OrganizationId })
            .HasPrincipalKey(x => new { x.Id, x.OrganizationId })
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasOne(x => x.Member)
            .WithMany()
            .HasForeignKey(x => new { x.MemberId, x.OrganizationId })
            .HasPrincipalKey(x => new { x.Id, x.OrganizationId })
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasIndex(x => new { x.QuizId, x.MemberId }).IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => new { x.MemberId, x.OrganizationId });
    }
}

public class OrganizationInvitationQuizConfiguration : IEntityTypeConfiguration<OrganizationInvitationQuiz>
{
    public void Configure(EntityTypeBuilder<OrganizationInvitationQuiz> b)
    {
        b.ToTable("organization_invitation_quiz");

        b.HasKey(x => new { x.InvitationId, x.QuizId });

        // a deleted quiz is no longer offered
        b.HasQueryFilter(x => x.Quiz.DeletedAt == null);

        b.HasOne(x => x.Invitation)
            .WithMany(x => x.Quizzes)
            .HasForeignKey(x => new { x.InvitationId, x.OrganizationId })
            .HasPrincipalKey(x => new { x.Id, x.OrganizationId })
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasOne(x => x.Quiz)
            .WithMany()
            .HasForeignKey(x => new { x.QuizId, x.OrganizationId })
            .HasPrincipalKey(x => new { x.Id, x.OrganizationId })
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasIndex(x => new { x.QuizId, x.OrganizationId });
    }
}
