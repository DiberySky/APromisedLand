using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261201044629_AddDeleteAuditAndRestrictEdgeCascade : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_edges_dst_node",
            table: "edges");

        migrationBuilder.DropForeignKey(
            name: "fk_edges_src_node",
            table: "edges");

        migrationBuilder.CreateTable(
            name: "delete_audit_log",
            columns: table => new
            {
                audit_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                entity_key = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                deleted_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                client_ip = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                request_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                trace_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_delete_audit_log", x => x.audit_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_delete_audit_entity",
            table: "delete_audit_log",
            columns: new[] { "entity_type", "deleted_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_delete_audit_time",
            table: "delete_audit_log",
            column: "deleted_at",
            descending: new bool[0]);

        migrationBuilder.AddForeignKey(
            name: "fk_edges_dst_node",
            table: "edges",
            column: "dst_vid",
            principalTable: "nodes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_edges_src_node",
            table: "edges",
            column: "src_vid",
            principalTable: "nodes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_edges_dst_node",
            table: "edges");

        migrationBuilder.DropForeignKey(
            name: "fk_edges_src_node",
            table: "edges");

        migrationBuilder.DropTable(
            name: "delete_audit_log");

        migrationBuilder.AddForeignKey(
            name: "fk_edges_dst_node",
            table: "edges",
            column: "dst_vid",
            principalTable: "nodes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_edges_src_node",
            table: "edges",
            column: "src_vid",
            principalTable: "nodes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }
}
