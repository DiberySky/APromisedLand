using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261212062355_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "attribute_audit_log",
            columns: table => new
            {
                audit_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                attribute_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                old_value = table.Column<string>(type: "text", nullable: true),
                new_value = table.Column<string>(type: "text", nullable: true),
                change_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                client_ip = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_attribute_audit_log", x => x.audit_id);
            });

        migrationBuilder.CreateTable(
            name: "binding_payload",
            columns: table => new
            {
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_binding_payload", x => x.entity_id);
            });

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

        migrationBuilder.CreateTable(
            name: "entity_type_catalog",
            columns: table => new
            {
                entity_type_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "manual"),
                is_record_table = table.Column<bool>(type: "boolean", nullable: false),
                has_time_column = table.Column<bool>(type: "boolean", nullable: false),
                validation_rule = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                display_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_entity_type_catalog", x => x.entity_type_id);
            });

        migrationBuilder.CreateTable(
            name: "inode_entity",
            columns: table => new
            {
                binding_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                inode_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                attached_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_inode_entity", x => x.binding_id);
            });

        migrationBuilder.CreateTable(
            name: "nodes",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                host_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Node"),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                line_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_nodes", x => x.id);
                table.ForeignKey(
                    name: "fk_nodes_line_id",
                    column: x => x.line_id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "option_sets",
            columns: table => new
            {
                option_set_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                set_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_sets", x => x.option_set_id);
            });

        migrationBuilder.CreateTable(
            name: "spaces",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_spaces", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "table_row",
            columns: table => new
            {
                row_entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                table_entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_table_row", x => x.row_entity_id);
            });

        migrationBuilder.CreateTable(
            name: "eav_tree_roots",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                binding_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_eav_tree_roots", x => x.id);
                table.ForeignKey(
                    name: "FK_eav_tree_roots_inode_entity_binding_id",
                    column: x => x.binding_id,
                    principalTable: "inode_entity",
                    principalColumn: "binding_id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "category_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_category_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_category_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "dept_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                has_children = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dept_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_dept_trees_dept_trees_parent_id",
                    column: x => x.parent_id,
                    principalTable: "dept_trees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_dept_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "eav_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                has_children = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_eav_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_eav_trees_eav_trees_parent_id",
                    column: x => x.parent_id,
                    principalTable: "eav_trees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_eav_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "info_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                has_children = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_info_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_info_trees_info_trees_parent_id",
                    column: x => x.parent_id,
                    principalTable: "info_trees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_info_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "space_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                has_children = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_space_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_space_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_space_trees_space_trees_parent_id",
                    column: x => x.parent_id,
                    principalTable: "space_trees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "spec_model_trees",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                parent_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                can_have_children = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                has_children = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_spec_model_trees", x => x.id);
                table.ForeignKey(
                    name: "FK_spec_model_trees_nodes_id",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_spec_model_trees_spec_model_trees_parent_id",
                    column: x => x.parent_id,
                    principalTable: "spec_model_trees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "attribute_catalog",
            columns: table => new
            {
                attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                attribute_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                data_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                is_searchable = table.Column<bool>(type: "boolean", nullable: false),
                is_sortable = table.Column<bool>(type: "boolean", nullable: false),
                is_list_visible = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                is_standalone = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                version = table.Column<int>(type: "integer", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                allowed_values = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                validation_rule = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                default_value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                ref_option_set_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_attribute_catalog", x => x.attribute_id);
                table.ForeignKey(
                    name: "FK_attribute_catalog_option_sets_ref_option_set_id",
                    column: x => x.ref_option_set_id,
                    principalTable: "option_sets",
                    principalColumn: "option_set_id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "option_items",
            columns: table => new
            {
                option_item_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                option_set_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                value = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_option_items", x => x.option_item_id);
                table.ForeignKey(
                    name: "FK_option_items_option_sets_option_set_id",
                    column: x => x.option_set_id,
                    principalTable: "option_sets",
                    principalColumn: "option_set_id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "edge_types",
            columns: table => new
            {
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                display_order = table.Column<int>(type: "integer", nullable: false),
                ttl_col = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                ttl_duration_seconds = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_edge_types", x => new { x.space_id, x.name });
                table.CheckConstraint("ck_edge_types_ttl", "(ttl_col IS NULL) = (ttl_duration_seconds IS NULL)");
                table.ForeignKey(
                    name: "fk_edge_types_space",
                    column: x => x.space_id,
                    principalTable: "spaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "lines",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_lines_space",
                    column: x => x.space_id,
                    principalTable: "spaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "space_nodes",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_space_nodes", x => x.id);
                table.ForeignKey(
                    name: "fk_space_nodes_node",
                    column: x => x.id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_space_nodes_space",
                    column: x => x.space_id,
                    principalTable: "spaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tag_projections",
            columns: table => new
            {
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                tag_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                source_attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                source_entity_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                schema_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_tag_projections", x => new { x.space_id, x.tag_name });
                table.ForeignKey(
                    name: "fk_tag_projections_space",
                    column: x => x.space_id,
                    principalTable: "spaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "attribute_values",
            columns: table => new
            {
                value_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false, defaultValueSql: "gen_random_uuid()::text"),
                entity_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                attribute_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                value_string = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                value_int = table.Column<long>(type: "bigint", nullable: true),
                value_decimal = table.Column<decimal>(type: "numeric(38,15)", precision: 38, scale: 15, nullable: true),
                value_bool = table.Column<bool>(type: "boolean", nullable: true),
                value_datetime = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                value_dateonly = table.Column<DateOnly>(type: "date", nullable: true),
                value_time = table.Column<TimeOnly>(type: "time(0) without time zone", nullable: true),
                value_jsonb = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_attribute_values", x => x.value_id);
                table.ForeignKey(
                    name: "FK_attribute_values_attribute_catalog_attribute_id",
                    column: x => x.attribute_id,
                    principalTable: "attribute_catalog",
                    principalColumn: "attribute_id",
                    onDelete: ReferentialAction.Restrict);
            });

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

        migrationBuilder.CreateTable(
            name: "edge_type_props",
            columns: table => new
            {
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                edge_type_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                prop_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                data_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                nullable = table.Column<bool>(type: "boolean", nullable: false),
                default_value = table.Column<JsonElement>(type: "jsonb", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                display_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_edge_type_props", x => new { x.space_id, x.edge_type_name, x.prop_name });
                table.CheckConstraint("ck_edge_type_props_notnull_default", "nullable OR default_value IS NOT NULL");
                table.ForeignKey(
                    name: "FK_edge_type_props_edge_types_space_id_edge_type_name",
                    columns: x => new { x.space_id, x.edge_type_name },
                    principalTable: "edge_types",
                    principalColumns: new[] { "space_id", "name" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "edges",
            columns: table => new
            {
                space_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                edge_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                src_vid = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                dst_vid = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                rank = table.Column<long>(type: "bigint", nullable: false),
                props = table.Column<JsonElement>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_edges", x => new { x.space_id, x.edge_type, x.src_vid, x.rank, x.dst_vid });
                table.ForeignKey(
                    name: "fk_edges_dst_node",
                    column: x => x.dst_vid,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_edges_edge_type",
                    columns: x => new { x.space_id, x.edge_type },
                    principalTable: "edge_types",
                    principalColumns: new[] { "space_id", "name" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_edges_src_node",
                    column: x => x.src_vid,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "line_terminals",
            columns: table => new
            {
                line_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                node_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                external_node_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                operating_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_line_terminals", x => new { x.line_id, x.node_id });
                table.ForeignKey(
                    name: "FK_line_terminals_lines_line_id",
                    column: x => x.line_id,
                    principalTable: "lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_lt_node",
                    column: x => x.node_id,
                    principalTable: "nodes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "nodes",
            columns: new[] { "id", "created_at", "description", "host_type", "line_id", "name", "updated_at" },
            values: new object[] { "d0000000-0000-4000-8000-000000000001", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "CategoryTree", null, "项目类型", null });

        migrationBuilder.InsertData(
            table: "spaces",
            columns: new[] { "id", "description", "name" },
            values: new object[] { "7a1e3f5d-9b2c-4a8e-1f0d-3c5b7e9a1c2d", "武汉供电段", "武汉供电段" });

        migrationBuilder.InsertData(
            table: "category_trees",
            columns: new[] { "id", "can_have_children", "description", "is_archived", "parent_id", "sort_order" },
            values: new object[] { "d0000000-0000-4000-8000-000000000001", true, "根分类", false, null, 0 });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entity",
            table: "attribute_audit_log",
            columns: new[] { "entity_id", "changed_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_audit_time",
            table: "attribute_audit_log",
            column: "changed_at");

        migrationBuilder.CreateIndex(
            name: "ix_attr_catalog_entity",
            table: "attribute_catalog",
            column: "entity_type");

        migrationBuilder.CreateIndex(
            name: "IX_attribute_catalog_ref_option_set_id",
            table: "attribute_catalog",
            column: "ref_option_set_id");

        migrationBuilder.CreateIndex(
            name: "uq_attr_catalog",
            table: "attribute_catalog",
            columns: new[] { "entity_type", "attribute_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_bool",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_bool" },
            filter: "value_bool IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_dateonly",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_dateonly" },
            filter: "value_dateonly IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_datetime",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_datetime" },
            filter: "value_datetime IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_decimal",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_decimal" },
            filter: "value_decimal IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_int",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_int" },
            filter: "value_int IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_string",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_string" },
            filter: "value_string IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_attr_time",
            table: "attribute_values",
            columns: new[] { "attribute_id", "value_time" },
            filter: "value_time IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_av_entity",
            table: "attribute_values",
            column: "entity_id");

        migrationBuilder.CreateIndex(
            name: "ix_av_entity_updated",
            table: "attribute_values",
            columns: new[] { "entity_id", "updated_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_av_jsonb",
            table: "attribute_values",
            column: "value_jsonb",
            filter: "value_jsonb IS NOT NULL")
            .Annotation("Npgsql:IndexMethod", "GIN");

        migrationBuilder.CreateIndex(
            name: "uq_av_entity_attr",
            table: "attribute_values",
            columns: new[] { "entity_id", "attribute_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_binding_payload_updated",
            table: "binding_payload",
            column: "updated_at");

        migrationBuilder.CreateIndex(
            name: "ix_category_trees_parent",
            table: "category_trees",
            column: "parent_id");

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

        migrationBuilder.CreateIndex(
            name: "ix_dept_trees_parent",
            table: "dept_trees",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_etr_binding",
            table: "eav_tree_roots",
            column: "binding_id");

        migrationBuilder.CreateIndex(
            name: "uq_etr_entity_attr",
            table: "eav_tree_roots",
            columns: new[] { "entity_id", "attribute_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_eav_trees_parent",
            table: "eav_trees",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_edges_dst",
            table: "edges",
            column: "dst_vid");

        migrationBuilder.CreateIndex(
            name: "ix_edges_props",
            table: "edges",
            column: "props",
            filter: "props IS NOT NULL")
            .Annotation("Npgsql:IndexMethod", "GIN");

        migrationBuilder.CreateIndex(
            name: "ix_edges_src",
            table: "edges",
            column: "src_vid");

        migrationBuilder.CreateIndex(
            name: "uq_entity_type",
            table: "entity_type_catalog",
            column: "entity_type",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_info_trees_parent",
            table: "info_trees",
            column: "parent_id");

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

        migrationBuilder.CreateIndex(
            name: "ix_inode_entity_inode",
            table: "inode_entity",
            column: "inode_id");

        migrationBuilder.CreateIndex(
            name: "ux_inode_entity_name",
            table: "inode_entity",
            columns: new[] { "inode_id", "entity_type", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_inode_entity_type_entity",
            table: "inode_entity",
            columns: new[] { "entity_type", "entity_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_line_terminals_external_node",
            table: "line_terminals",
            column: "external_node_id");

        migrationBuilder.CreateIndex(
            name: "IX_line_terminals_node_id",
            table: "line_terminals",
            column: "node_id");

        migrationBuilder.CreateIndex(
            name: "ix_lines_space",
            table: "lines",
            column: "space_id");

        migrationBuilder.CreateIndex(
            name: "ix_nodes_line_id",
            table: "nodes",
            column: "line_id");

        migrationBuilder.CreateIndex(
            name: "ix_option_items_set",
            table: "option_items",
            column: "option_set_id");

        migrationBuilder.CreateIndex(
            name: "uq_option_item_value",
            table: "option_items",
            columns: new[] { "option_set_id", "value" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "uq_option_set",
            table: "option_sets",
            columns: new[] { "entity_type", "set_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_space_nodes_space",
            table: "space_nodes",
            column: "space_id");

        migrationBuilder.CreateIndex(
            name: "ix_space_trees_parent",
            table: "space_trees",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_spec_model_trees_parent",
            table: "spec_model_trees",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_table_row_table_order",
            table: "table_row",
            columns: new[] { "table_entity_id", "display_order" });

        migrationBuilder.CreateIndex(
            name: "ix_tag_projections_source_attribute",
            table: "tag_projections",
            column: "source_attribute_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attribute_audit_log");

        migrationBuilder.DropTable(
            name: "attribute_values");

        migrationBuilder.DropTable(
            name: "binding_payload");

        migrationBuilder.DropTable(
            name: "category_trees");

        migrationBuilder.DropTable(
            name: "delete_audit_log");

        migrationBuilder.DropTable(
            name: "dept_trees");

        migrationBuilder.DropTable(
            name: "eav_tree_roots");

        migrationBuilder.DropTable(
            name: "eav_trees");

        migrationBuilder.DropTable(
            name: "edge_type_props");

        migrationBuilder.DropTable(
            name: "edges");

        migrationBuilder.DropTable(
            name: "entity_type_catalog");

        migrationBuilder.DropTable(
            name: "info_trees");

        migrationBuilder.DropTable(
            name: "inode_attribute");

        migrationBuilder.DropTable(
            name: "line_terminals");

        migrationBuilder.DropTable(
            name: "option_items");

        migrationBuilder.DropTable(
            name: "space_nodes");

        migrationBuilder.DropTable(
            name: "space_trees");

        migrationBuilder.DropTable(
            name: "spec_model_trees");

        migrationBuilder.DropTable(
            name: "table_row");

        migrationBuilder.DropTable(
            name: "tag_projections");

        migrationBuilder.DropTable(
            name: "inode_entity");

        migrationBuilder.DropTable(
            name: "edge_types");

        migrationBuilder.DropTable(
            name: "attribute_catalog");

        migrationBuilder.DropTable(
            name: "lines");

        migrationBuilder.DropTable(
            name: "nodes");

        migrationBuilder.DropTable(
            name: "option_sets");

        migrationBuilder.DropTable(
            name: "spaces");
    }
}
