using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotePipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "ak_users_tenant_id_id",
                table: "users",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tags = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customers", x => x.id);
                    table.UniqueConstraint("ak_customers_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_customers_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    current_revision = table.Column<int>(type: "integer", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotes", x => x.id);
                    table.UniqueConstraint("ak_quotes_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_quotes_state", "state IN ('Draft', 'Sent', 'Revising', 'Won', 'Lost', 'Abandoned')");
                    table.ForeignKey(
                        name: "fk_quotes_customers",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalTable: "customers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_users_created_by",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_users_responsible",
                        columns: x => new { x.tenant_id, x.responsible_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_no = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    scope_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_revisions", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_revisions_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quote_revisions_quotes",
                        columns: x => new { x.tenant_id, x.quote_id },
                        principalTable: "quotes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quote_revisions_users_created_by",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_customers_tenant_id_normalized_name",
                table: "customers",
                columns: new[] { "tenant_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quote_revisions_tenant_id_created_by_user_id",
                table: "quote_revisions",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_quote_revisions_tenant_id_quote_id_revision_no",
                table: "quote_revisions",
                columns: new[] { "tenant_id", "quote_id", "revision_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_created_by_user_id",
                table: "quotes",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_customer_id",
                table: "quotes",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_responsible_user_id",
                table: "quotes",
                columns: new[] { "tenant_id", "responsible_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_state_opened_on",
                table: "quotes",
                columns: new[] { "tenant_id", "state", "opened_on" });

            migrationBuilder.CreateIndex(
                name: "ux_quotes_tenant_id_number",
                table: "quotes",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            // The number counter of BR-3: one row per tenant and year, raised under its row lock in the
            // transaction that inserts the quote (PipelineStore), so concurrent openings never share a
            // number and a rolled-back opening leaves no gap.
            migrationBuilder.Sql("""
                CREATE TABLE quote_number_counters (
                    tenant_id uuid NOT NULL REFERENCES organizations (id) ON DELETE RESTRICT,
                    year integer NOT NULL,
                    last_sequence integer NOT NULL CHECK (last_sequence > 0),
                    CONSTRAINT pk_quote_number_counters PRIMARY KEY (tenant_id, year));
                """);

            // Tenant isolation, as in the first migration, on every new table. Revisions are append-only
            // (BR-5): the application account may read and add them, never change or delete them.
            migrationBuilder.Sql("""
                ALTER TABLE customers ENABLE ROW LEVEL SECURITY;
                ALTER TABLE customers FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON customers
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE ON customers TO app_runtime;

                ALTER TABLE quote_number_counters ENABLE ROW LEVEL SECURITY;
                ALTER TABLE quote_number_counters FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON quote_number_counters
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE ON quote_number_counters TO app_runtime;

                ALTER TABLE quotes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE quotes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON quotes
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE ON quotes TO app_runtime;

                ALTER TABLE quote_revisions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE quote_revisions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON quote_revisions
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT ON quote_revisions TO app_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE quote_number_counters;");

            migrationBuilder.DropTable(
                name: "quote_revisions");

            migrationBuilder.DropTable(
                name: "quotes");

            migrationBuilder.DropTable(
                name: "customers");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_users_tenant_id_id",
                table: "users");
        }
    }
}
