using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UcpIntegrator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SecretAllowedHosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "allowed_hosts",
                table: "vault_secrets",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            // Secrets stored before the binding existed: the one the live connector authenticates with is bound to the
            // hosts that connector already calls (its base URL and allowed URLs), so the upgrade does not cut the store
            // off. Every other secret stays bound to no host until an admin lists its hosts.
            migrationBuilder.Sql(
                """
                UPDATE vault_secrets s
                SET allowed_hosts = live.hosts
                FROM (
                    SELECT v.definition->'auth'->>'secretRef' AS name,
                           ARRAY(
                               SELECT DISTINCT lower(substring(u FROM '^[A-Za-z][A-Za-z0-9+.-]*://([^/:?#@\[\]]+)'))
                               FROM (
                                   SELECT v.definition->>'baseUrl' AS u
                                   UNION ALL
                                   SELECT jsonb_array_elements_text(
                                       CASE WHEN jsonb_typeof(v.definition->'allowedUrls') = 'array' THEN v.definition->'allowedUrls' ELSE '[]'::jsonb END)
                               ) urls
                               WHERE substring(u FROM '^[A-Za-z][A-Za-z0-9+.-]*://([^/:?#@\[\]]+)') IS NOT NULL
                           ) AS hosts
                    FROM connectors c
                    JOIN connector_versions v ON v.connector_id = c.id AND v.number = c.active_version_number
                ) live
                WHERE s.name = live.name;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "allowed_hosts",
                table: "vault_secrets");
        }
    }
}
