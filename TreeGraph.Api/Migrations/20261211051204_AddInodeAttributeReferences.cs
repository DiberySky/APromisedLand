using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261211051204_AddInodeAttributeReferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_standalone",
            table: "attribute_catalog",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "inode_attribute",
            columns: table => new
            {
                binding_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                inode_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                name_override = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                display_order = table.Column<int>(type: "integer", nullable: false),
                attached_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_inode_attribute", x => x.binding_id);
                table.ForeignKey(
                    name: "FK_inode_attribute_attribute_catalog_attribute_id",
                    column: x => x.attribute_id,
                    principalTable: "attribute_catalog",
                    principalColumn: "attribute_id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_inode_attribute_attribute_id",
            table: "inode_attribute",
            column: "attribute_id");

        migrationBuilder.CreateIndex(
            name: "ix_inode_attribute_inode",
            table: "inode_attribute",
            column: "inode_id");

        migrationBuilder.CreateIndex(
            name: "ux_inode_attribute_entity",
            table: "inode_attribute",
            column: "entity_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_inode_attribute_ref",
            table: "inode_attribute",
            columns: new[] { "inode_id", "attribute_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "inode_attribute");

        migrationBuilder.DropColumn(
            name: "is_standalone",
            table: "attribute_catalog");
    }
}
