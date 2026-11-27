using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ACCloud.DocumentStudio.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "document_jobs",
                schema: "document_studio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    file_size = table.Column<long>(type: "bigint", nullable: true),
                    file_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    webhook_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    webhook_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    webhook_attempts = table.Column<int>(type: "integer", nullable: false),
                    webhook_last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    webhook_delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_jobs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_jobs_status",
                schema: "document_studio",
                table: "document_jobs",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "document_jobs",
                schema: "document_studio");
        }
    }
}
