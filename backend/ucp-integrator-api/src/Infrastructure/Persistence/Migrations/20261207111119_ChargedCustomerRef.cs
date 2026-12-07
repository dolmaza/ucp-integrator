using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChargedCustomerRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_checkout_sessions_linked_identity_id_completed_at",
                table: "checkout_sessions");

            migrationBuilder.AddColumn<string>(
                name: "charged_customer_ref",
                table: "checkout_sessions",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            // Saved-card charges already made keep counting toward their customer's daily limit after the upgrade:
            // each is given the customer of the link it was charged through.
            migrationBuilder.Sql(
                """
                UPDATE checkout_sessions s
                SET charged_customer_ref = l.customer_ref
                FROM identity_links l
                WHERE s.linked_identity_id = l.id::text AND s.payment_path = 'SavedToken';
                """);

            migrationBuilder.CreateIndex(
                name: "ix_checkout_sessions_charged_customer_ref_completed_at",
                table: "checkout_sessions",
                columns: new[] { "charged_customer_ref", "completed_at" },
                filter: "charged_customer_ref IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_checkout_sessions_charged_customer_ref_completed_at",
                table: "checkout_sessions");

            migrationBuilder.DropColumn(
                name: "charged_customer_ref",
                table: "checkout_sessions");

            migrationBuilder.CreateIndex(
                name: "ix_checkout_sessions_linked_identity_id_completed_at",
                table: "checkout_sessions",
                columns: new[] { "linked_identity_id", "completed_at" },
                filter: "linked_identity_id IS NOT NULL");
        }
    }
}
