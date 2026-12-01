using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Energo.Persistence.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImmutableAuditHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION exchange.reject_audit_mutation() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Audit history is append-only'
                        USING ERRCODE = '55000';
                END;
                $$;
                CREATE TRIGGER audit_history_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON exchange.audit_entry
                    FOR EACH STATEMENT EXECUTE FUNCTION exchange.reject_audit_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER audit_history_append_only ON exchange.audit_entry;
                DROP FUNCTION exchange.reject_audit_mutation();
                """);
        }
    }
}
