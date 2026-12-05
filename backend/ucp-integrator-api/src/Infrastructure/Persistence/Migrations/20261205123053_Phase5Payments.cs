using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase5Payments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "charged_amount_minor",
                table: "checkout_sessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                table: "checkout_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completion_started_at",
                table: "checkout_sessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "linked_identity_id",
                table: "checkout_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "order_label",
                table: "checkout_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "order_url",
                table: "checkout_sessions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_handler_id",
                table: "checkout_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_path",
                table: "checkout_sessions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_url",
                table: "checkout_sessions",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "platform_order_ref",
                table: "checkout_sessions",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "checkout_order_snapshots",
                columns: table => new
                {
                    checkout_session_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_checkout_order_snapshots", x => x.checkout_session_id);
                    table.ForeignKey(
                        name: "fk_checkout_order_snapshots_checkout_sessions_checkout_session",
                        column: x => x.checkout_session_id,
                        principalTable: "checkout_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "payment_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    hosted_page_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    cash_on_delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    wallet_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    wallet_handler = table.Column<string>(type: "jsonb", nullable: true),
                    saved_card_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    saved_card_max_per_order_minor = table.Column<long>(type: "bigint", nullable: false),
                    saved_card_max_per_day_minor = table.Column<long>(type: "bigint", nullable: false),
                    saved_card_categories = table.Column<string[]>(type: "text[]", nullable: false),
                    liability_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    liability_accepted_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_settings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_checkout_sessions_linked_identity_id_completed_at",
                table: "checkout_sessions",
                columns: new[] { "linked_identity_id", "completed_at" },
                filter: "linked_identity_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checkout_order_snapshots");

            migrationBuilder.DropTable(
                name: "payment_settings");

            migrationBuilder.DropIndex(
                name: "ix_checkout_sessions_linked_identity_id_completed_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "charged_amount_minor",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "completion_started_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "linked_identity_id",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "order_label",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "order_url",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "payment_handler_id",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "payment_path",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "payment_url",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "platform_order_ref",
                table: "checkout_sessions");
        }
    }
}
