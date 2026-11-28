using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PubBackend.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTeams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "team",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    profile_image = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    join_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team", x => x.id);
                    table.ForeignKey(
                        name: "fk_team_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team_member",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<short>(type: "smallint", nullable: false),
                    can_apply = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team_member", x => x.id);
                    table.CheckConstraint("ck_team_member_owner_can_apply", "role <> 1 OR can_apply");
                    table.CheckConstraint("ck_team_member_role", "role IN (1, 2)");
                    table.ForeignKey(
                        name: "fk_team_member_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_member_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_member_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_member_app_user_user_id",
                        column: x => x.user_id,
                        principalTable: "app_user",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_team_member_team_team_id",
                        column: x => x.team_id,
                        principalTable: "team",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "team_request",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    invited_by_id = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    responded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team_request", x => x.id);
                    table.CheckConstraint("ck_team_request_answer", "(status = 1) = (responded_at IS NULL)");
                    table.CheckConstraint("ck_team_request_invited_by", "(kind = 1) OR (invited_by_id IS NULL)");
                    table.CheckConstraint("ck_team_request_kind", "kind IN (1, 2)");
                    table.CheckConstraint("ck_team_request_status", "status BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_team_request_app_user_invited_by_id",
                        column: x => x.invited_by_id,
                        principalTable: "app_user",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_team_request_app_user_user_id",
                        column: x => x.user_id,
                        principalTable: "app_user",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_team_request_team_team_id",
                        column: x => x.team_id,
                        principalTable: "team",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_team_created_by_id",
                table: "team",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_deleted_by_id",
                table: "team",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_join_code",
                table: "team",
                column: "join_code",
                unique: true,
                filter: "join_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_updated_by_id",
                table: "team",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_member_created_by_id",
                table: "team_member",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_member_deleted_by_id",
                table: "team_member",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_member_updated_by_id",
                table: "team_member",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_member_user_id",
                table: "team_member",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_team_member_current",
                table: "team_member",
                columns: new[] { "team_id", "user_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_team_member_one_owner",
                table: "team_member",
                column: "team_id",
                unique: true,
                filter: "role = 1 AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_team_member_owns_one",
                table: "team_member",
                column: "user_id",
                unique: true,
                filter: "role = 1 AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_team_request_invited_by_id",
                table: "team_request",
                column: "invited_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_team_request_user_id",
                table: "team_request",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_team_request_one_pending",
                table: "team_request",
                columns: new[] { "team_id", "user_id" },
                unique: true,
                filter: "status = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "team_member");

            migrationBuilder.DropTable(
                name: "team_request");

            migrationBuilder.DropTable(
                name: "team");
        }
    }
}
