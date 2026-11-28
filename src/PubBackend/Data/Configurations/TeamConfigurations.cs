using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

public class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> b)
    {
        b.ToTable("team");

        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.Property(x => x.JoinCode).HasMaxLength(32);
        b.HasAuditColumns();

        b.HasIndex(x => x.JoinCode).IsUnique().HasFilter("join_code IS NOT NULL");
    }
}

public class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> b)
    {
        b.ToTable("team_member", t =>
        {
            t.HasCheckConstraint("ck_team_member_role", "role IN (1, 2)");
            // the owner can always sign the team up
            t.HasCheckConstraint("ck_team_member_owner_can_apply", "role <> 1 OR can_apply");
        });

        b.Property(x => x.Role).HasConversion<short>();
        b.HasAuditColumns();

        b.HasOne(x => x.Team).WithMany(x => x.Members).HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.ClientNoAction);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.ClientNoAction);

        // among current members: one membership per user and team, one owner per team, one owned team per user
        b.HasIndex(x => new { x.TeamId, x.UserId }, "ux_team_member_current")
            .HasDatabaseName("ux_team_member_current").IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => x.TeamId, "ux_team_member_one_owner")
            .HasDatabaseName("ux_team_member_one_owner").IsUnique().HasFilter("role = 1 AND deleted_at IS NULL");
        b.HasIndex(x => x.UserId, "ux_team_member_owns_one")
            .HasDatabaseName("ux_team_member_owns_one").IsUnique().HasFilter("role = 1 AND deleted_at IS NULL");
        b.HasIndex(x => x.UserId, "ix_team_member_user_id").HasDatabaseName("ix_team_member_user_id");
    }
}

public class TeamRequestConfiguration : IEntityTypeConfiguration<TeamRequest>
{
    public void Configure(EntityTypeBuilder<TeamRequest> b)
    {
        b.ToTable("team_request", t =>
        {
            t.HasCheckConstraint("ck_team_request_kind", "kind IN (1, 2)");
            t.HasCheckConstraint("ck_team_request_status", "status BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_team_request_answer", "(status = 1) = (responded_at IS NULL)");
            // invitations name who sent them, applications do not
            t.HasCheckConstraint("ck_team_request_invited_by", "(kind = 1) OR (invited_by_id IS NULL)");
        });

        b.Property(x => x.Kind).HasConversion<short>();
        b.Property(x => x.Status).HasConversion<short>();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        // a deleted team's requests are gone with it
        b.HasQueryFilter(x => x.Team.DeletedAt == null);

        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.ClientNoAction);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.ClientNoAction);
        b.HasOne(x => x.InvitedBy).WithMany().HasForeignKey(x => x.InvitedById).OnDelete(DeleteBehavior.ClientNoAction);

        // at most one open request per team and user, in either direction
        b.HasIndex(x => new { x.TeamId, x.UserId }, "ux_team_request_one_pending")
            .HasDatabaseName("ux_team_request_one_pending").IsUnique().HasFilter("status = 1");
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.InvitedById);
    }
}
