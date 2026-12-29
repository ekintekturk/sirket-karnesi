using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EventLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "event_log_since",
                table: "organizations",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddUniqueConstraint(
                name: "ak_revenue_lines_tenant_id_id",
                table: "revenue_lines",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "event_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    values = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_event_entries", x => x.id);
                    table.CheckConstraint("ck_event_entries_kind", "kind IN ('JobOpened', 'LineCollected', 'CollectionUndone', 'JobCompleted', 'JobCancelled', 'QuoteSent', 'QuoteHandedOver', 'QuoteWon', 'QuoteLost', 'QuoteAbandoned')");
                    table.CheckConstraint("ck_event_entries_subject", "(job_id IS NULL) <> (quote_id IS NULL) AND (line_id IS NULL OR job_id IS NOT NULL)");
                    table.CheckConstraint("ck_event_entries_values", "jsonb_typeof(\"values\") = 'object'");
                    table.ForeignKey(
                        name: "fk_event_entries_jobs",
                        columns: x => new { x.tenant_id, x.job_id },
                        principalTable: "jobs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_event_entries_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_event_entries_quotes",
                        columns: x => new { x.tenant_id, x.quote_id },
                        principalTable: "quotes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_event_entries_revenue_lines",
                        columns: x => new { x.tenant_id, x.line_id },
                        principalTable: "revenue_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_event_entries_users_actor",
                        columns: x => new { x.tenant_id, x.actor_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_event_entries_tenant_id_actor_user_id",
                table: "event_entries",
                columns: new[] { "tenant_id", "actor_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_event_entries_tenant_id_job_id_id",
                table: "event_entries",
                columns: new[] { "tenant_id", "job_id", "id" },
                descending: new[] { false, false, true },
                filter: "job_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_event_entries_tenant_id_line_id",
                table: "event_entries",
                columns: new[] { "tenant_id", "line_id" });

            migrationBuilder.CreateIndex(
                name: "ix_event_entries_tenant_id_quote_id_id",
                table: "event_entries",
                columns: new[] { "tenant_id", "quote_id", "id" },
                descending: new[] { false, false, true },
                filter: "quote_id IS NOT NULL");

            // Spec 0012: tenant isolation, and append-only (R4) — the application may read and add an entry,
            // never change or delete one: no UPDATE or DELETE grant.
            migrationBuilder.Sql("""
                ALTER TABLE event_entries ENABLE ROW LEVEL SECURITY;
                ALTER TABLE event_entries FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON event_entries
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT ON event_entries TO app_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "event_entries");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_revenue_lines_tenant_id_id",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "event_log_since",
                table: "organizations");
        }
    }
}
