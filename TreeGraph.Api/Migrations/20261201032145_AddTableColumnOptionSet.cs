using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261201032145_AddTableColumnOptionSet : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ref_option_set_id",
            table: "custom_table_columns",
            type: "character varying(36)",
            maxLength: 36,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_custom_table_columns_ref_option_set_id",
            table: "custom_table_columns",
            column: "ref_option_set_id");

        migrationBuilder.AddForeignKey(
            name: "FK_custom_table_columns_option_sets_ref_option_set_id",
            table: "custom_table_columns",
            column: "ref_option_set_id",
            principalTable: "option_sets",
            principalColumn: "option_set_id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_custom_table_columns_option_sets_ref_option_set_id",
            table: "custom_table_columns");

        migrationBuilder.DropIndex(
            name: "IX_custom_table_columns_ref_option_set_id",
            table: "custom_table_columns");

        migrationBuilder.DropColumn(
            name: "ref_option_set_id",
            table: "custom_table_columns");
    }
}
