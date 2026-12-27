using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Jobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contract_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    start_year = table.Column<int>(type: "integer", nullable: false),
                    start_month = table.Column<int>(type: "integer", nullable: false),
                    template = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    installments = table.Column<int>(type: "integer", nullable: true),
                    monthly_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    end_year = table.Column<int>(type: "integer", nullable: true),
                    end_month = table.Column<int>(type: "integer", nullable: true),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jobs", x => x.id);
                    table.UniqueConstraint("ak_jobs_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_jobs_contract_amount", "contract_amount > 0 AND contract_amount <= 999999999999 AND contract_amount = trunc(contract_amount)");
                    table.CheckConstraint("ck_jobs_number", "number = 'JOB-' || lpad(sequence::text, greatest(4, length(sequence::text)), '0')");
                    table.CheckConstraint("ck_jobs_start_month", "start_month BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_jobs_state", "state IN ('Active')");
                    table.CheckConstraint("ck_jobs_template", "template IN ('OneOff', 'EqualInstallments', 'MonthlyRecurring')");
                    table.CheckConstraint("ck_jobs_template_fields", "(template = 'EqualInstallments') = (installments IS NOT NULL) AND (template = 'MonthlyRecurring') = (monthly_amount IS NOT NULL AND end_year IS NOT NULL AND end_month IS NOT NULL) AND (template = 'MonthlyRecurring' OR (end_year IS NULL AND end_month IS NULL))");
                    table.ForeignKey(
                        name: "fk_jobs_customers",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalTable: "customers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jobs_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jobs_quotes",
                        columns: x => new { x.tenant_id, x.quote_id },
                        principalTable: "quotes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jobs_users_created_by",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_jobs_users_responsible",
                        columns: x => new { x.tenant_id, x.responsible_user_id },
                        principalTable: "users",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "revenue_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month_number = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revenue_lines", x => x.id);
                    table.CheckConstraint("ck_revenue_lines_amount", "amount > 0");
                    table.CheckConstraint("ck_revenue_lines_month", "month_number BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_revenue_lines_state", "state IN ('Pending')");
                    table.ForeignKey(
                        name: "fk_revenue_lines_jobs",
                        columns: x => new { x.tenant_id, x.job_id },
                        principalTable: "jobs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_revenue_lines_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_jobs_tenant_id_created_by_user_id",
                table: "jobs",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_jobs_tenant_id_customer_id",
                table: "jobs",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_jobs_tenant_id_responsible_user_id",
                table: "jobs",
                columns: new[] { "tenant_id", "responsible_user_id" });

            migrationBuilder.CreateIndex(
                name: "ux_jobs_tenant_id_number",
                table: "jobs",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_jobs_tenant_id_quote_id",
                table: "jobs",
                columns: new[] { "tenant_id", "quote_id" },
                unique: true,
                filter: "quote_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_tenant_id_job_id_year_month_number",
                table: "revenue_lines",
                columns: new[] { "tenant_id", "job_id", "year", "month_number" });

            // The job counter of BR-3: one row per tenant, never reset, raised under its row lock in the
            // transaction that inserts the job (JobStore).
            migrationBuilder.Sql("""
                CREATE TABLE job_number_counters (
                    tenant_id uuid NOT NULL REFERENCES organizations (id) ON DELETE RESTRICT,
                    last_sequence integer NOT NULL CHECK (last_sequence > 0),
                    CONSTRAINT pk_job_number_counters PRIMARY KEY (tenant_id));
                """);

            // Tenant isolation on every new table. Jobs and lines are only read and added in spec 0007;
            // collections (0008) grant what they need.
            migrationBuilder.Sql("""
                ALTER TABLE job_number_counters ENABLE ROW LEVEL SECURITY;
                ALTER TABLE job_number_counters FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON job_number_counters
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE ON job_number_counters TO app_runtime;

                ALTER TABLE jobs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE jobs FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON jobs
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT ON jobs TO app_runtime;

                ALTER TABLE revenue_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE revenue_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON revenue_lines
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT ON revenue_lines TO app_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE job_number_counters;");

            migrationBuilder.DropTable(
                name: "revenue_lines");

            migrationBuilder.DropTable(
                name: "jobs");
        }
    }
}
