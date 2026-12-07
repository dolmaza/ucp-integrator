using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MandateRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "cash_on_delivery_needs_mandate",
                table: "payment_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "hosted_page_needs_mandate",
                table: "payment_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "wallet_needs_mandate",
                table: "payment_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ap2_negotiated",
                table: "checkout_sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cash_on_delivery_needs_mandate",
                table: "payment_settings");

            migrationBuilder.DropColumn(
                name: "hosted_page_needs_mandate",
                table: "payment_settings");

            migrationBuilder.DropColumn(
                name: "wallet_needs_mandate",
                table: "payment_settings");

            migrationBuilder.DropColumn(
                name: "ap2_negotiated",
                table: "checkout_sessions");
        }
    }
}
