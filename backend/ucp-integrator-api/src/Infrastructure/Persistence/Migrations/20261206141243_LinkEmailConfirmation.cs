using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LinkEmailConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "email_code_expires_at",
                table: "oauth_authorization_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "email_code_failures",
                table: "oauth_authorization_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "email_code_hash",
                table: "oauth_authorization_requests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "email_code_sends",
                table: "oauth_authorization_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "email_code_sent_at",
                table: "oauth_authorization_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "masked_email",
                table: "oauth_authorization_requests",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "email_sender",
                table: "identity_linking_settings",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "email_code_expires_at",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "email_code_failures",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "email_code_hash",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "email_code_sends",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "email_code_sent_at",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "masked_email",
                table: "oauth_authorization_requests");

            migrationBuilder.DropColumn(
                name: "email_sender",
                table: "identity_linking_settings");
        }
    }
}
