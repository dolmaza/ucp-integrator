using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_actions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    admin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    client_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    details = table.Column<string>(type: "jsonb", nullable: true),
                    succeeded = table.Column<bool>(type: "boolean", nullable: false),
                    error_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_admin_actions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_action_id",
                table: "admin_actions",
                columns: new[] { "action", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_admin_actions_admin_id",
                table: "admin_actions",
                column: "admin_id");

            // Append-only (security review M7): a row is written once. Updates, deletes and truncation are refused
            // for every role, the application's included. A database owner can still drop the trigger; that leaves
            // a trace in the server's own log, not here.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION admin_actions_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'admin_actions is append-only' USING ERRCODE = 'insufficient_privilege';
                END $$;

                CREATE TRIGGER admin_actions_no_change BEFORE UPDATE OR DELETE ON admin_actions
                    FOR EACH ROW EXECUTE FUNCTION admin_actions_append_only();

                CREATE TRIGGER admin_actions_no_truncate BEFORE TRUNCATE ON admin_actions
                    FOR EACH STATEMENT EXECUTE FUNCTION admin_actions_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "admin_actions");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS admin_actions_append_only();");
        }
    }
}
