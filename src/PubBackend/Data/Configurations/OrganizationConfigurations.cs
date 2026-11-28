using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

public class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.ToTable("organization");

        b.Property(x => x.Name).HasColumnType("citext");
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.Name).IsUnique();
    }
}

public class OrganizationMemberConfiguration : IEntityTypeConfiguration<OrganizationMember>
{
    public void Configure(EntityTypeBuilder<OrganizationMember> b)
    {
        b.ToTable("organization_member", t => t.HasCheckConstraint("ck_organization_member_role", "role BETWEEN 1 AND 3"));

        b.HasKey(x => new { x.OrganizationId, x.UserId });

        b.Property(x => x.Role).HasConversion<short>();
        b.Property(x => x.JoinedAt).HasDefaultValueSql("now()");

        b.HasOne(x => x.Organization)
            .WithMany(x => x.Members)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // one owner per organization, one owned organization per user
        // (named indexes, so the filtered ones and the plain one on user_id are separate indexes)
        b.HasIndex(x => x.OrganizationId, "ux_organization_member_one_owner").HasDatabaseName("ux_organization_member_one_owner").IsUnique().HasFilter("role = 1");
        b.HasIndex(x => x.UserId, "ux_organization_member_owns_one").HasDatabaseName("ux_organization_member_owns_one").IsUnique().HasFilter("role = 1");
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

        b.HasOne(x => x.Organization)
            .WithMany(x => x.Invitations)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.InvitedBy)
            .WithMany()
            .HasForeignKey(x => x.InvitedById)
            .OnDelete(DeleteBehavior.SetNull);

        // at most one open invitation per user and organization
        b.HasIndex(x => new { x.OrganizationId, x.UserId }, "ux_organization_invitation_one_pending").IsUnique().HasFilter("status = 1");
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.InvitedById);
    }
}
