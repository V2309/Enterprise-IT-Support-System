using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeskPilot.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceBorrowing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "device_borrow_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    borrower_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    borrower_department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    borrower_phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    borrower_email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    machine_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    borrow_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expected_return_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    actual_return_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    purpose = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    initial_condition = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    return_condition = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    handled_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_device_borrow_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_device_borrow_records_devices_device_id",
                        column: x => x.device_id,
                        principalTable: "devices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_device_borrow_records_borrower_department",
                table: "device_borrow_records",
                column: "borrower_department");

            migrationBuilder.CreateIndex(
                name: "ix_device_borrow_records_borrower_name",
                table: "device_borrow_records",
                column: "borrower_name");

            migrationBuilder.CreateIndex(
                name: "ix_device_borrow_records_device_id",
                table: "device_borrow_records",
                column: "device_id");

            migrationBuilder.CreateIndex(
                name: "ix_device_borrow_records_expected_return_date",
                table: "device_borrow_records",
                column: "expected_return_date");

            migrationBuilder.CreateIndex(
                name: "ix_device_borrow_records_status",
                table: "device_borrow_records",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "device_borrow_records");
        }
    }
}
