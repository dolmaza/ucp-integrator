using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase10MonitoringAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "escalated_at",
                table: "checkout_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ready_at",
                table: "checkout_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "audit_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    transport = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    operation = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    capability = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    agent_profile_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    buyer_linked = table.Column<bool>(type: "boolean", nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    resource_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    resource_status = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    request_masked = table.Column<string>(type: "text", nullable: true),
                    response_masked = table.Column<string>(type: "text", nullable: true),
                    request_sealed = table.Column<string>(type: "text", nullable: true),
                    response_sealed = table.Column<string>(type: "text", nullable: true),
                    truncated = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "audit_reveals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_reveals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "upstream_call_stats",
                columns: table => new
                {
                    bucket_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    operation = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    calls = table.Column<int>(type: "integer", nullable: false),
                    platform_errors = table.Column<int>(type: "integer", nullable: false),
                    transport_errors = table.Column<int>(type: "integer", nullable: false),
                    mapping_errors = table.Column<int>(type: "integer", nullable: false),
                    total_ms = table.Column<long>(type: "bigint", nullable: false),
                    max_ms = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_upstream_call_stats", x => new { x.bucket_start, x.operation });
                });

            migrationBuilder.CreateIndex(
                name: "ix_checkout_sessions_created_at",
                table: "checkout_sessions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_agent_profile_url_occurred_at",
                table: "audit_entries",
                columns: new[] { "agent_profile_url", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_occurred_at_id",
                table: "audit_entries",
                columns: new[] { "occurred_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_operation_occurred_at",
                table: "audit_entries",
                columns: new[] { "operation", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_request_id",
                table: "audit_entries",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_resource_id",
                table: "audit_entries",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_reveals_entry_id",
                table: "audit_reveals",
                column: "entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_reveals_revealed_at",
                table: "audit_reveals",
                column: "revealed_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_entries");

            migrationBuilder.DropTable(
                name: "audit_reveals");

            migrationBuilder.DropTable(
                name: "upstream_call_stats");

            migrationBuilder.DropIndex(
                name: "ix_checkout_sessions_created_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "escalated_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "ready_at",
                table: "checkout_sessions");
        }
    }
}
