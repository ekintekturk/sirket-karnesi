using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SirketKarnesi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "password_hash",
                table: "users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sign_in_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    family_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credential_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sign_in_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_sign_in_sessions_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sign_in_sessions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_sessions_credential_hash",
                table: "sign_in_sessions",
                column: "credential_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_sessions_family_id",
                table: "sign_in_sessions",
                column: "family_id");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_sessions_tenant_id",
                table: "sign_in_sessions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_sessions_user_id",
                table: "sign_in_sessions",
                column: "user_id");

            // Tenant isolation, as in the first migration.
            migrationBuilder.Sql("""
                ALTER TABLE sign_in_sessions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sign_in_sessions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sign_in_sessions
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE ON sign_in_sessions TO app_runtime;
                """);

            // The one way to a user before the tenant is known (spec 0002, R7; ADR 0002). The function
            // runs as app_sign_in_lookup, which can read four columns of users and nothing else. Its
            // search_path is fixed and every name carries its schema, so nothing planted elsewhere
            // (pg_temp included) is used. The role and its schema come from deploy/postgres/init-roles.sh.
            migrationBuilder.Sql("""
                GRANT SELECT (id, tenant_id, password_hash, normalized_email) ON public.users TO app_sign_in_lookup;
                CREATE POLICY sign_in_lookup ON public.users FOR SELECT TO app_sign_in_lookup USING (true);
                SET LOCAL ROLE app_sign_in_lookup;
                CREATE FUNCTION sign_in.find_sign_in_identity(normalized_email text)
                    RETURNS TABLE (user_id uuid, tenant_id uuid, password_hash text)
                    LANGUAGE sql STABLE SECURITY DEFINER
                    SET search_path = pg_catalog, pg_temp
                    AS $$
                        SELECT u.id, u.tenant_id, u.password_hash::text
                        FROM public.users u
                        WHERE u.normalized_email OPERATOR(pg_catalog.=) find_sign_in_identity.normalized_email
                        LIMIT 1
                    $$;
                REVOKE ALL ON FUNCTION sign_in.find_sign_in_identity(text) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sign_in.find_sign_in_identity(text) TO app_runtime;
                RESET ROLE;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                SET LOCAL ROLE app_sign_in_lookup;
                DROP FUNCTION sign_in.find_sign_in_identity(text);
                RESET ROLE;
                DROP POLICY sign_in_lookup ON public.users;
                REVOKE SELECT (id, tenant_id, password_hash, normalized_email) ON public.users FROM app_sign_in_lookup;
                """);

            migrationBuilder.DropTable(
                name: "sign_in_sessions");

            migrationBuilder.DropColumn(
                name: "password_hash",
                table: "users");
        }
    }
}
