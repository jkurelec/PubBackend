using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

// Nothing here is deleted for real: the foreign keys neither cascade nor touch loaded rows (ClientNoAction),
// and an accidental hard delete fails in the database.
// Unique indexes only count rows that are not deleted, so a deleted organization's name can be used again.
public class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.ToTable("organization");

        b.Property(x => x.Name).HasColumnType("citext");
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.HasAuditColumns();

        b.HasIndex(x => x.Name).IsUnique().HasFilter("deleted_at IS NULL");
    }
}

public class OrganizationMemberConfiguration : IEntityTypeConfiguration<OrganizationMember>
{
    public void Configure(EntityTypeBuilder<OrganizationMember> b)
    {
        b.ToTable("organization_member", t => t.HasCheckConstraint("ck_organization_member_role", "role BETWEEN 1 AND 3"));

        b.Property(x => x.Role).HasConversion<short>();
        b.HasAuditColumns();

        b.HasOne(x => x.Organization)
            .WithMany(x => x.Members)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        // what quiz hosts point at, so a host's quiz and membership are of the same organization
        b.HasAlternateKey(x => new { x.Id, x.OrganizationId });

        // among current members: one membership per user and organization, one owner per organization,
        // one owned organization per user
        b.HasIndex(x => new { x.OrganizationId, x.UserId }, "ux_organization_member_current")
            .HasDatabaseName("ux_organization_member_current").IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => x.OrganizationId, "ux_organization_member_one_owner")
            .HasDatabaseName("ux_organization_member_one_owner").IsUnique().HasFilter("role = 1 AND deleted_at IS NULL");
        b.HasIndex(x => x.UserId, "ux_organization_member_owns_one")
            .HasDatabaseName("ux_organization_member_owns_one").IsUnique().HasFilter("role = 1 AND deleted_at IS NULL");
        b.HasIndex(x => x.UserId, "ix_organization_member_user_id").HasDatabaseName("ix_organization_member_user_id");
    }
}

public class OrganizationInvitationConfiguration : IEntityTypeConfiguration<OrganizationInvitation>
{
    public void Configure(EntityTypeBuilder<OrganizationInvitation> b)
    {
        b.ToTable("organization_invitation", t =>
        {
            // an invitation is never for the owner role
            t.HasCheckConstraint("ck_organization_invitation_role", "role IN (2, 3)");
            t.HasCheckConstraint("ck_organization_invitation_status", "status BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_organization_invitation_answer", "(status = 1) = (responded_at IS NULL)");
        });

        b.Property(x => x.Role).HasConversion<short>();
        b.Property(x => x.Status).HasConversion<short>();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        // a deleted organization's invitations are gone with it
        b.HasQueryFilter(x => x.Organization.DeletedAt == null);

        b.HasOne(x => x.Organization)
            .WithMany(x => x.Invitations)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        b.HasOne(x => x.InvitedBy)
            .WithMany()
            .HasForeignKey(x => x.InvitedById)
            .OnDelete(DeleteBehavior.ClientNoAction);

        // what the invitation's quizzes point at, so they are of the inviting organization
        b.HasAlternateKey(x => new { x.Id, x.OrganizationId });

        // at most one open invitation per user and organization
        b.HasIndex(x => new { x.OrganizationId, x.UserId }, "ux_organization_invitation_one_pending").IsUnique().HasFilter("status = 1");
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.InvitedById);
    }
}
