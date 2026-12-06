using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SmsLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "allowed_country_codes",
                table: "identity_linking_settings",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{995}'");

            migrationBuilder.AddColumn<int>(
                name: "max_sms_per_hour",
                table: "identity_linking_settings",
                type: "integer",
                nullable: false,
                defaultValue: 200);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "allowed_country_codes",
                table: "identity_linking_settings");

            migrationBuilder.DropColumn(
                name: "max_sms_per_hour",
                table: "identity_linking_settings");
        }
    }
}
