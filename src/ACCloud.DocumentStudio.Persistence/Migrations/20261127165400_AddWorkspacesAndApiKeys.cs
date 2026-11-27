using System;
using ACCloud.DocumentStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ACCloud.DocumentStudio.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkspacesAndApiKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                schema: "document_studio",
                table: "templates",
                type: "uuid",
                nullable: false,
                defaultValue: Workspace.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "api_key_id",
                schema: "document_studio",
                table: "document_jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                schema: "document_studio",
                table: "document_jobs",
                type: "uuid",
                nullable: false,
                defaultValue: Workspace.DefaultId);

            migrationBuilder.CreateTable(
                name: "workspaces",
                schema: "document_studio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workspaces", x => x.id);
                });

            // Los datos anteriores a la Fase 4 quedan en este workspace.
            migrationBuilder.InsertData(
                schema: "document_studio",
                table: "workspaces",
                columns: new[] { "id", "name", "status", "created_at", "updated_at" },
                values: new object[] { Workspace.DefaultId, "Predeterminado", "Active", DateTime.UtcNow, DateTime.UtcNow });

            migrationBuilder.CreateTable(
                name: "api_keys",
                schema: "document_studio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prefix = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_api_keys", x => x.id);
                    table.ForeignKey(
                        name: "fk_api_keys_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalSchema: "document_studio",
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_templates_workspace_id",
                schema: "document_studio",
                table: "templates",
                column: "workspace_id");

            migrationBuilder.CreateIndex(
                name: "ix_document_jobs_workspace_id_created_at",
                schema: "document_studio",
                table: "document_jobs",
                columns: new[] { "workspace_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_api_keys_prefix",
                schema: "document_studio",
                table: "api_keys",
                column: "prefix",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_api_keys_workspace_id",
                schema: "document_studio",
                table: "api_keys",
                column: "workspace_id");

            migrationBuilder.AddForeignKey(
                name: "fk_document_jobs_workspaces_workspace_id",
                schema: "document_studio",
                table: "document_jobs",
                column: "workspace_id",
                principalSchema: "document_studio",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_templates_workspaces_workspace_id",
                schema: "document_studio",
                table: "templates",
                column: "workspace_id",
                principalSchema: "document_studio",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // El valor por defecto solo servía para asignar las filas existentes.
            migrationBuilder.Sql("ALTER TABLE document_studio.templates ALTER COLUMN workspace_id DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE document_studio.document_jobs ALTER COLUMN workspace_id DROP DEFAULT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_document_jobs_workspaces_workspace_id",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropForeignKey(
                name: "fk_templates_workspaces_workspace_id",
                schema: "document_studio",
                table: "templates");

            migrationBuilder.DropTable(
                name: "api_keys",
                schema: "document_studio");

            migrationBuilder.DropTable(
                name: "workspaces",
                schema: "document_studio");

            migrationBuilder.DropIndex(
                name: "ix_templates_workspace_id",
                schema: "document_studio",
                table: "templates");

            migrationBuilder.DropIndex(
                name: "ix_document_jobs_workspace_id_created_at",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                schema: "document_studio",
                table: "templates");

            migrationBuilder.DropColumn(
                name: "api_key_id",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                schema: "document_studio",
                table: "document_jobs");
        }
    }
}
