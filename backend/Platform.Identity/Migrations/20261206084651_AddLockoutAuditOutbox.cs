using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddLockoutAuditOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lockout_audit_outbox",
                schema: "identity",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    lockout_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lockout_audit_outbox", x => x.event_id);
                    table.CheckConstraint("ck_lockout_audit_correlation", "correlation_id ~ '^[A-Za-z0-9._-]{1,64}$'");
                    table.CheckConstraint("ck_lockout_audit_ids", "event_id <> '00000000-0000-0000-0000-000000000000'::uuid AND service_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_lockout_audit_times", "isfinite(lockout_started_at) AND isfinite(lockout_end) AND lockout_end > lockout_started_at");
                    table.ForeignKey(
                        name: "FK_lockout_audit_outbox_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "identity",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lockout_audit_deliveries",
                schema: "identity",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    claim_token = table.Column<Guid>(type: "uuid", nullable: true),
                    claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    parked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lockout_audit_deliveries", x => x.event_id);
                    table.CheckConstraint("ck_lockout_delivery_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_lockout_delivery_claim", "(claim_token IS NULL) = (claimed_until IS NULL)");
                    table.CheckConstraint("ck_lockout_delivery_failure", "last_failure IS NULL OR last_failure IN ('unavailable', 'event_id_conflict', 'invalid_saved_facts', 'rejected')");
                    table.CheckConstraint("ck_lockout_delivery_terminal", "acknowledged_at IS NULL OR parked_at IS NULL");
                    table.ForeignKey(
                        name: "FK_lockout_audit_deliveries_lockout_audit_outbox_event_id",
                        column: x => x.event_id,
                        principalSchema: "identity",
                        principalTable: "lockout_audit_outbox",
                        principalColumn: "event_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lockout_audit_due",
                schema: "identity",
                table: "lockout_audit_deliveries",
                columns: new[] { "next_attempt_at", "event_id" },
                filter: "acknowledged_at IS NULL AND parked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_lockout_audit_outbox_account_id",
                schema: "identity",
                table: "lockout_audit_outbox",
                column: "account_id");
            migrationBuilder.Sql("""
                CREATE FUNCTION identity.reject_lockout_audit_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Lockout audit facts are immutable' USING ERRCODE = '55000';
                END;
                $$;
                CREATE TRIGGER lockout_audit_immutable BEFORE UPDATE ON identity.lockout_audit_outbox
                FOR EACH ROW EXECUTE FUNCTION identity.reject_lockout_audit_update();
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lockout_audit_deliveries",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "lockout_audit_outbox",
                schema: "identity");
            migrationBuilder.Sql("DROP FUNCTION identity.reject_lockout_audit_update();");

        }
    }
}
