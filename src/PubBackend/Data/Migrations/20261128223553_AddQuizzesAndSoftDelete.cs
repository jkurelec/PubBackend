using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PubBackend.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddQuizzesAndSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_location_app_user_created_by_id",
                table: "location");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_app_user_invited_by_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_app_user_user_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_organization_organization_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_app_user_user_id",
                table: "organization_member");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_organization_organization_id",
                table: "organization_member");

            migrationBuilder.DropPrimaryKey(
                name: "pk_organization_member",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ux_organization_member_one_owner",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ux_organization_member_owns_one",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ix_organization_name",
                table: "organization");

            migrationBuilder.DropIndex(
                name: "ix_location_osm_type_osm_id",
                table: "location");

            migrationBuilder.RenameColumn(
                name: "joined_at",
                table: "organization_member",
                newName: "created_at");

            migrationBuilder.AddColumn<int>(
                name: "id",
                table: "organization_member",
                type: "integer",
                nullable: false,
                defaultValue: 0)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<int>(
                name: "created_by_id",
                table: "organization_member",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "deleted_at",
                table: "organization_member",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "deleted_by_id",
                table: "organization_member",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "organization_member",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "updated_by_id",
                table: "organization_member",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "created_by_id",
                table: "organization",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "deleted_at",
                table: "organization",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "deleted_by_id",
                table: "organization",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "organization",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "updated_by_id",
                table: "organization",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "deleted_at",
                table: "location",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "deleted_by_id",
                table: "location",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "location",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "updated_by_id",
                table: "location",
                type: "integer",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_organization_member_id_organization_id",
                table: "organization_member",
                columns: new[] { "id", "organization_id" });

            migrationBuilder.AddPrimaryKey(
                name: "pk_organization_member",
                table: "organization_member",
                column: "id");

            migrationBuilder.AddUniqueConstraint(
                name: "ak_organization_invitation_id_organization_id",
                table: "organization_invitation",
                columns: new[] { "id", "organization_id" });

            migrationBuilder.CreateTable(
                name: "quiz",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    organization_id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "citext", nullable: false),
                    profile_image = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: false, defaultValue: 1000),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz", x => x.id);
                    table.UniqueConstraint("ak_quizzes_id_organization_id", x => new { x.id, x.organization_id });
                    table.ForeignKey(
                        name: "fk_quiz_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_organization_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organization",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "quiz_category",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "citext", nullable: false),
                    parent_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_category", x => x.id);
                    table.ForeignKey(
                        name: "fk_quiz_category_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_quiz_category_parent_id",
                        column: x => x.parent_id,
                        principalTable: "quiz_category",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "organization_invitation_quiz",
                columns: table => new
                {
                    invitation_id = table.Column<int>(type: "integer", nullable: false),
                    quiz_id = table.Column<int>(type: "integer", nullable: false),
                    organization_id = table.Column<int>(type: "integer", nullable: false),
                    manage_editions = table.Column<bool>(type: "boolean", nullable: false),
                    manage_questions = table.Column<bool>(type: "boolean", nullable: false),
                    manage_applications = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_organization_invitation_quiz", x => new { x.invitation_id, x.quiz_id });
                    table.ForeignKey(
                        name: "fk_organization_invitation_quiz_organization_invitation_invita",
                        columns: x => new { x.invitation_id, x.organization_id },
                        principalTable: "organization_invitation",
                        principalColumns: new[] { "id", "organization_id" });
                    table.ForeignKey(
                        name: "fk_organization_invitation_quiz_quizzes_quiz_id_organization_id",
                        columns: x => new { x.quiz_id, x.organization_id },
                        principalTable: "quiz",
                        principalColumns: new[] { "id", "organization_id" });
                });

            migrationBuilder.CreateTable(
                name: "quiz_host",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    organization_id = table.Column<int>(type: "integer", nullable: false),
                    quiz_id = table.Column<int>(type: "integer", nullable: false),
                    member_id = table.Column<int>(type: "integer", nullable: false),
                    manage_editions = table.Column<bool>(type: "boolean", nullable: false),
                    manage_questions = table.Column<bool>(type: "boolean", nullable: false),
                    manage_applications = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_host", x => x.id);
                    table.ForeignKey(
                        name: "fk_quiz_host_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_host_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_host_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_host_organization_member_member_id_organization_id",
                        columns: x => new { x.member_id, x.organization_id },
                        principalTable: "organization_member",
                        principalColumns: new[] { "id", "organization_id" });
                    table.ForeignKey(
                        name: "fk_quiz_host_quiz_quiz_id_organization_id",
                        columns: x => new { x.quiz_id, x.organization_id },
                        principalTable: "quiz",
                        principalColumns: new[] { "id", "organization_id" });
                });

            migrationBuilder.CreateTable(
                name: "quiz_location",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    quiz_id = table.Column<int>(type: "integer", nullable: false),
                    location_id = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_location", x => x.id);
                    table.ForeignKey(
                        name: "fk_quiz_location_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_location_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_location_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_location_location_location_id",
                        column: x => x.location_id,
                        principalTable: "location",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_quiz_location_quiz_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "quiz",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "quiz_category_link",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    quiz_id = table.Column<int>(type: "integer", nullable: false),
                    category_id = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by_id = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_category_link", x => x.id);
                    table.ForeignKey(
                        name: "fk_quiz_category_link_app_user_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_link_app_user_deleted_by_id",
                        column: x => x.deleted_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_link_app_user_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "app_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_category_link_quiz_category_category_id",
                        column: x => x.category_id,
                        principalTable: "quiz_category",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_quiz_category_link_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "quiz",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_organization_member_created_by_id",
                table: "organization_member",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_member_deleted_by_id",
                table: "organization_member",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_member_updated_by_id",
                table: "organization_member",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ux_organization_member_current",
                table: "organization_member",
                columns: new[] { "organization_id", "user_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_organization_member_one_owner",
                table: "organization_member",
                column: "organization_id",
                unique: true,
                filter: "role = 1 AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_organization_member_owns_one",
                table: "organization_member",
                column: "user_id",
                unique: true,
                filter: "role = 1 AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_organization_created_by_id",
                table: "organization",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_deleted_by_id",
                table: "organization",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_name",
                table: "organization",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_organization_updated_by_id",
                table: "organization",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_location_deleted_by_id",
                table: "location",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_location_osm_type_osm_id",
                table: "location",
                columns: new[] { "osm_type", "osm_id" },
                unique: true,
                filter: "osm_id IS NOT NULL AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_location_updated_by_id",
                table: "location",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_organization_invitation_quiz_invitation_id_organization_id",
                table: "organization_invitation_quiz",
                columns: new[] { "invitation_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_organization_invitation_quiz_quiz_id_organization_id",
                table: "organization_invitation_quiz",
                columns: new[] { "quiz_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quiz_created_by_id",
                table: "quiz",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_deleted_by_id",
                table: "quiz",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_organization_id_name",
                table: "quiz",
                columns: new[] { "organization_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_updated_by_id",
                table: "quiz",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_created_by_id",
                table: "quiz_category",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_deleted_by_id",
                table: "quiz_category",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_parent_id_name",
                table: "quiz_category",
                columns: new[] { "parent_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_updated_by_id",
                table: "quiz_category",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_link_category_id",
                table: "quiz_category_link",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_link_created_by_id",
                table: "quiz_category_link",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_link_deleted_by_id",
                table: "quiz_category_link",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_link_quiz_id_category_id",
                table: "quiz_category_link",
                columns: new[] { "quiz_id", "category_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_category_link_updated_by_id",
                table: "quiz_category_link",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_created_by_id",
                table: "quiz_host",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_deleted_by_id",
                table: "quiz_host",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_member_id_organization_id",
                table: "quiz_host",
                columns: new[] { "member_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_quiz_id_member_id",
                table: "quiz_host",
                columns: new[] { "quiz_id", "member_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_quiz_id_organization_id",
                table: "quiz_host",
                columns: new[] { "quiz_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quiz_host_updated_by_id",
                table: "quiz_host",
                column: "updated_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_location_created_by_id",
                table: "quiz_location",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_location_deleted_by_id",
                table: "quiz_location",
                column: "deleted_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_location_location_id",
                table: "quiz_location",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_location_quiz_id_location_id",
                table: "quiz_location",
                columns: new[] { "quiz_id", "location_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_location_updated_by_id",
                table: "quiz_location",
                column: "updated_by_id");

            migrationBuilder.AddForeignKey(
                name: "fk_location_app_user_created_by_id",
                table: "location",
                column: "created_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_location_app_user_deleted_by_id",
                table: "location",
                column: "deleted_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_location_app_user_updated_by_id",
                table: "location",
                column: "updated_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_app_user_created_by_id",
                table: "organization",
                column: "created_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_app_user_deleted_by_id",
                table: "organization",
                column: "deleted_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_app_user_updated_by_id",
                table: "organization",
                column: "updated_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_app_user_invited_by_id",
                table: "organization_invitation",
                column: "invited_by_id",
                principalTable: "app_user",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_app_user_user_id",
                table: "organization_invitation",
                column: "user_id",
                principalTable: "app_user",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_organization_organization_id",
                table: "organization_invitation",
                column: "organization_id",
                principalTable: "organization",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_app_user_created_by_id",
                table: "organization_member",
                column: "created_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_app_user_deleted_by_id",
                table: "organization_member",
                column: "deleted_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_app_user_updated_by_id",
                table: "organization_member",
                column: "updated_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_app_user_user_id",
                table: "organization_member",
                column: "user_id",
                principalTable: "app_user",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_organization_organization_id",
                table: "organization_member",
                column: "organization_id",
                principalTable: "organization",
                principalColumn: "id");

            // starter categories; admins rename, move and add to them in the admin app
            migrationBuilder.Sql("""
                INSERT INTO quiz_category (name) VALUES
                    ('General knowledge'), ('Music'), ('Sport'), ('Film & TV'), ('History'),
                    ('Geography'), ('Science'), ('Literature'), ('Art');

                INSERT INTO quiz_category (name, parent_id)
                SELECT c.name, p.id
                FROM (VALUES
                    ('Music', 'Pop'), ('Music', 'Rock'),
                    ('Sport', 'Football'), ('Sport', 'Basketball'),
                    ('Film & TV', 'Movies'), ('Film & TV', 'TV series'),
                    ('Science', 'Biology'), ('Science', 'Physics')) AS c(parent, name)
                JOIN quiz_category p ON p.name = c.parent AND p.parent_id IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_location_app_user_created_by_id",
                table: "location");

            migrationBuilder.DropForeignKey(
                name: "fk_location_app_user_deleted_by_id",
                table: "location");

            migrationBuilder.DropForeignKey(
                name: "fk_location_app_user_updated_by_id",
                table: "location");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_app_user_created_by_id",
                table: "organization");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_app_user_deleted_by_id",
                table: "organization");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_app_user_updated_by_id",
                table: "organization");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_app_user_invited_by_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_app_user_user_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_invitation_organization_organization_id",
                table: "organization_invitation");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_app_user_created_by_id",
                table: "organization_member");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_app_user_deleted_by_id",
                table: "organization_member");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_app_user_updated_by_id",
                table: "organization_member");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_app_user_user_id",
                table: "organization_member");

            migrationBuilder.DropForeignKey(
                name: "fk_organization_member_organization_organization_id",
                table: "organization_member");

            migrationBuilder.DropTable(
                name: "organization_invitation_quiz");

            migrationBuilder.DropTable(
                name: "quiz_category_link");

            migrationBuilder.DropTable(
                name: "quiz_host");

            migrationBuilder.DropTable(
                name: "quiz_location");

            migrationBuilder.DropTable(
                name: "quiz_category");

            migrationBuilder.DropTable(
                name: "quiz");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_organization_member_id_organization_id",
                table: "organization_member");

            migrationBuilder.DropPrimaryKey(
                name: "pk_organization_member",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ix_organization_member_created_by_id",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ix_organization_member_deleted_by_id",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ix_organization_member_updated_by_id",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ux_organization_member_current",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ux_organization_member_one_owner",
                table: "organization_member");

            migrationBuilder.DropIndex(
                name: "ux_organization_member_owns_one",
                table: "organization_member");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_organization_invitation_id_organization_id",
                table: "organization_invitation");

            migrationBuilder.DropIndex(
                name: "ix_organization_created_by_id",
                table: "organization");

            migrationBuilder.DropIndex(
                name: "ix_organization_deleted_by_id",
                table: "organization");

            migrationBuilder.DropIndex(
                name: "ix_organization_name",
                table: "organization");

            migrationBuilder.DropIndex(
                name: "ix_organization_updated_by_id",
                table: "organization");

            migrationBuilder.DropIndex(
                name: "ix_location_deleted_by_id",
                table: "location");

            migrationBuilder.DropIndex(
                name: "ix_location_osm_type_osm_id",
                table: "location");

            migrationBuilder.DropIndex(
                name: "ix_location_updated_by_id",
                table: "location");

            migrationBuilder.DropColumn(
                name: "id",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "created_by_id",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "deleted_by_id",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "updated_by_id",
                table: "organization_member");

            migrationBuilder.DropColumn(
                name: "created_by_id",
                table: "organization");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "organization");

            migrationBuilder.DropColumn(
                name: "deleted_by_id",
                table: "organization");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "organization");

            migrationBuilder.DropColumn(
                name: "updated_by_id",
                table: "organization");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "location");

            migrationBuilder.DropColumn(
                name: "deleted_by_id",
                table: "location");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "location");

            migrationBuilder.DropColumn(
                name: "updated_by_id",
                table: "location");

            migrationBuilder.RenameColumn(
                name: "created_at",
                table: "organization_member",
                newName: "joined_at");

            migrationBuilder.AddPrimaryKey(
                name: "pk_organization_member",
                table: "organization_member",
                columns: new[] { "organization_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_organization_member_one_owner",
                table: "organization_member",
                column: "organization_id",
                unique: true,
                filter: "role = 1");

            migrationBuilder.CreateIndex(
                name: "ux_organization_member_owns_one",
                table: "organization_member",
                column: "user_id",
                unique: true,
                filter: "role = 1");

            migrationBuilder.CreateIndex(
                name: "ix_organization_name",
                table: "organization",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_location_osm_type_osm_id",
                table: "location",
                columns: new[] { "osm_type", "osm_id" },
                unique: true,
                filter: "osm_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_location_app_user_created_by_id",
                table: "location",
                column: "created_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_app_user_invited_by_id",
                table: "organization_invitation",
                column: "invited_by_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_app_user_user_id",
                table: "organization_invitation",
                column: "user_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_invitation_organization_organization_id",
                table: "organization_invitation",
                column: "organization_id",
                principalTable: "organization",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_app_user_user_id",
                table: "organization_member",
                column: "user_id",
                principalTable: "app_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_organization_member_organization_organization_id",
                table: "organization_member",
                column: "organization_id",
                principalTable: "organization",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
