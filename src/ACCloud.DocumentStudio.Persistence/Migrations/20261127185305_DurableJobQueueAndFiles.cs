using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ACCloud.DocumentStudio.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DurableJobQueueAndFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "attempts",
                schema: "document_studio",
                table: "document_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "locked_until",
                schema: "document_studio",
                table: "document_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payload",
                schema: "document_studio",
                table: "document_jobs",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "generated_files",
                schema: "document_studio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_generated_files", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_jobs_status_created_at",
                schema: "document_studio",
                table: "document_jobs",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_generated_files_expires_at",
                schema: "document_studio",
                table: "generated_files",
                column: "expires_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "generated_files",
                schema: "document_studio");

            migrationBuilder.DropIndex(
                name: "ix_document_jobs_status_created_at",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropColumn(
                name: "attempts",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropColumn(
                name: "locked_until",
                schema: "document_studio",
                table: "document_jobs");

            migrationBuilder.DropColumn(
                name: "payload",
                schema: "document_studio",
                table: "document_jobs");
        }
    }
}
