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

            // Secrets stored before the binding existed: one a live connector authenticates with is bound to the
            // hosts that connector already calls (its base URL and allowed URLs), so the upgrade does not cut the store
            // off. Every other secret stays bound to no host until an admin lists its hosts. A URL's explicit port is
            // kept (host:port admits that port only), an IPv6 literal is written as bindings write it, without brackets, and a secret several
            // connectors share is bound to the hosts of all of them.
            migrationBuilder.Sql(
                """
                UPDATE vault_secrets s
                SET allowed_hosts = live.hosts
                FROM (
                    SELECT found.name, array_agg(DISTINCT found.host) AS hosts
                    FROM (
                        SELECT v.definition->'auth'->>'secretRef' AS name,
                               lower(regexp_replace(substring(urls.u FROM
                                   '^[A-Za-z][A-Za-z0-9+.-]*://(\[[0-9A-Fa-f:.]+\](?::[0-9]{1,5})?|[^/:?#@\[\]]+(?::[0-9]{1,5})?)(?:[/?#]|$)'),
                                   '^\[([0-9A-Fa-f:.]+)\]', '\1')) AS host
                        FROM connectors c
                        JOIN connector_versions v ON v.connector_id = c.id AND v.number = c.active_version_number
                        CROSS JOIN LATERAL (
                            SELECT v.definition->>'baseUrl' AS u
                            UNION ALL
                            SELECT jsonb_array_elements_text(
                                CASE WHEN jsonb_typeof(v.definition->'allowedUrls') = 'array' THEN v.definition->'allowedUrls' ELSE '[]'::jsonb END)
                        ) urls
                    ) found
                    WHERE found.name IS NOT NULL AND found.host IS NOT NULL
                    GROUP BY found.name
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
