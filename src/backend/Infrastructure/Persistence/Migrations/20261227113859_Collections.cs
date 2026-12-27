using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Collections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_revenue_lines_state",
                table: "revenue_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_jobs_state",
                table: "jobs");

            migrationBuilder.AddColumn<DateOnly>(
                name: "collected_on",
                table: "revenue_lines",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "note",
                table: "revenue_lines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "ck_revenue_lines_collection",
                table: "revenue_lines",
                sql: "(state = 'Collected') = (collected_on IS NOT NULL) AND (note IS NULL OR state = 'Collected')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_revenue_lines_state",
                table: "revenue_lines",
                sql: "state IN ('Pending', 'Collected', 'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_state",
                table: "jobs",
                sql: "state IN ('Active', 'Completed', 'Cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_version",
                table: "jobs",
                sql: "version >= 0");

            // Spec 0008: only the columns a collection, an undo, a completion or a cancellation writes;
            // still no DELETE, and row-level security is unchanged (plan 0008, Files).
            migrationBuilder.Sql("""
                GRANT UPDATE (state, version) ON jobs TO app_runtime;
                GRANT UPDATE (state, amount, collected_on, note) ON revenue_lines TO app_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                REVOKE UPDATE (state, version) ON jobs FROM app_runtime;
                REVOKE UPDATE (state, amount, collected_on, note) ON revenue_lines FROM app_runtime;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_revenue_lines_collection",
                table: "revenue_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_revenue_lines_state",
                table: "revenue_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_jobs_state",
                table: "jobs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_jobs_version",
                table: "jobs");

            migrationBuilder.DropColumn(
                name: "collected_on",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "note",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "version",
                table: "jobs");

            migrationBuilder.AddCheckConstraint(
                name: "ck_revenue_lines_state",
                table: "revenue_lines",
                sql: "state IN ('Pending')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_state",
                table: "jobs",
                sql: "state IN ('Active')");
        }
    }
}
