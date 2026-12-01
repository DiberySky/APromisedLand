using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261201005023_RemoveIsDeletedColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "uq_option_set",
            table: "option_sets");

        migrationBuilder.DropIndex(
            name: "uq_entity_type",
            table: "entity_type_catalog");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "tag_projections");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "tag_projections");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "option_sets");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "option_items");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "entity_type_catalog");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "custom_table_definitions");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "custom_table_columns");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "composite_type_definitions");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "composite_field_definitions");

        migrationBuilder.CreateIndex(
            name: "uq_option_set",
            table: "option_sets",
            columns: new[] { "entity_type", "set_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "uq_entity_type",
            table: "entity_type_catalog",
            column: "entity_type",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "uq_option_set",
            table: "option_sets");

        migrationBuilder.DropIndex(
            name: "uq_entity_type",
            table: "entity_type_catalog");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "tag_projections",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "tag_projections",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "option_sets",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "option_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "entity_type_catalog",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "custom_table_definitions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "custom_table_columns",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "composite_type_definitions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "composite_field_definitions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "uq_option_set",
            table: "option_sets",
            columns: new[] { "entity_type", "set_name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "uq_entity_type",
            table: "entity_type_catalog",
            column: "entity_type",
            unique: true,
            filter: "is_deleted = false");
    }
}
