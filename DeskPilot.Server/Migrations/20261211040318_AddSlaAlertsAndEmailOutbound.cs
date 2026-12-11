using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DeskPilot.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddSlaAlertsAndEmailOutbound : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "specialties_json",
                table: "users",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "category",
                table: "tickets",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Software");

            migrationBuilder.AddColumn<DateTime>(
                name: "escalated_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "escalated_to_name",
                table: "tickets",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "escalated_to_user_id",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "first_response_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_escalated",
                table: "tickets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "priority",
                table: "tickets",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Medium");

            migrationBuilder.AddColumn<DateTime>(
                name: "sla_due_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "sla_warning_sent_at",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "triage_source",
                table: "tickets",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Rule");

            migrationBuilder.AddColumn<bool>(
                name: "is_critical",
                table: "machines",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "alert_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rule_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    event_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    machine_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    action_taken = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    related_ticket_id = table.Column<int>(type: "integer", nullable: true),
                    email_sent = table.Column<bool>(type: "boolean", nullable: false),
                    email_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "alert_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, defaultValue: ""),
                    metric_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    threshold_value = table.Column<double>(type: "double precision", nullable: false, defaultValue: 90.0),
                    duration_seconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 180),
                    cooldown_minutes = table.Column<int>(type: "integer", nullable: false, defaultValue: 30),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "High"),
                    category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Hardware"),
                    auto_remediate_command = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    create_ticket_on_trigger = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    send_email_on_trigger = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    critical_machines_only = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notification_channels",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    config_json = table.Column<string>(type: "text", nullable: false, defaultValue: "{}"),
                    subscribed_events_json = table.Column<string>(type: "text", nullable: false, defaultValue: "[]"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_channels", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sla_policies",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    target_minutes = table.Column<int>(type: "integer", nullable: false),
                    warning_before_minutes = table.Column<int>(type: "integer", nullable: false),
                    auto_escalate = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sla_policies", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tickets_category",
                table: "tickets",
                column: "category");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_escalated_to_user_id",
                table: "tickets",
                column: "escalated_to_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_priority",
                table: "tickets",
                column: "priority");

            migrationBuilder.CreateIndex(
                name: "ix_tickets_sla_due_at",
                table: "tickets",
                column: "sla_due_at");

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_created_at",
                table: "alert_events",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_event_type_created_at",
                table: "alert_events",
                columns: new[] { "event_type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_machine_name",
                table: "alert_events",
                column: "machine_name");

            migrationBuilder.CreateIndex(
                name: "ix_alert_rules_is_enabled_metric_type",
                table: "alert_rules",
                columns: new[] { "is_enabled", "metric_type" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_channels_channel_type",
                table: "notification_channels",
                column: "channel_type");

            migrationBuilder.CreateIndex(
                name: "ix_sla_policies_priority",
                table: "sla_policies",
                column: "priority",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_tickets_users_escalated_to_user_id",
                table: "tickets",
                column: "escalated_to_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_tickets_users_escalated_to_user_id",
                table: "tickets");

            migrationBuilder.DropTable(
                name: "alert_events");

            migrationBuilder.DropTable(
                name: "alert_rules");

            migrationBuilder.DropTable(
                name: "notification_channels");

            migrationBuilder.DropTable(
                name: "sla_policies");

            migrationBuilder.DropIndex(
                name: "ix_tickets_category",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "ix_tickets_escalated_to_user_id",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "ix_tickets_priority",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "ix_tickets_sla_due_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "specialties_json",
                table: "users");

            migrationBuilder.DropColumn(
                name: "category",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "escalated_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "escalated_to_name",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "escalated_to_user_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "first_response_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "is_escalated",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "priority",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_due_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sla_warning_sent_at",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "triage_source",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "is_critical",
                table: "machines");
        }
    }
}
