using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuoteClosing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                table: "quotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "closed_by_user_id",
                table: "quotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "closed_on",
                table: "quotes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "loss_reason",
                table: "quotes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "outcome_note",
                table: "quotes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "quotes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_closed_by_user_id",
                table: "quotes",
                columns: new[] { "tenant_id", "closed_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_closed_on",
                table: "quotes",
                columns: new[] { "tenant_id", "closed_on" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_closing",
                table: "quotes",
                sql: "(state IN ('Won', 'Lost', 'Abandoned')) = (closed_on IS NOT NULL AND closed_at IS NOT NULL AND closed_by_user_id IS NOT NULL) AND (state IN ('Won', 'Lost', 'Abandoned') OR (closed_on IS NULL AND closed_at IS NULL AND closed_by_user_id IS NULL AND outcome_note IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_loss_reason",
                table: "quotes",
                sql: "(state = 'Lost') = (loss_reason IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_quotes_loss_reason_value",
                table: "quotes",
                sql: "loss_reason IN ('Price', 'Competitor', 'Timing', 'Other')");

            migrationBuilder.AddForeignKey(
                name: "fk_quotes_users_closed_by",
                table: "quotes",
                columns: new[] { "tenant_id", "closed_by_user_id" },
                principalTable: "users",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_quotes_users_closed_by",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "ix_quotes_tenant_id_closed_by_user_id",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "ix_quotes_tenant_id_closed_on",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_closing",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_loss_reason",
                table: "quotes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quotes_loss_reason_value",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "closed_at",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "closed_by_user_id",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "closed_on",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "loss_reason",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "outcome_note",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "version",
                table: "quotes");
        }
    }
}
