using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TreeGraph.Api.Migrations;

/// <inheritdoc />
public partial class _20261209175528_RemoveSpaceTypeAndSeedSpaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // 彻底移除三条内置空间（类型/单位/知识库）并解耦图同步：
        // 1) 收集空间树子树、空间节点、线路及线路节点的完整 nodes 集合
        // 2) 按 Restrict 依赖清理边、端子、实体挂载、宿主行及 nodes 身份行
        // 3) 删除 spaces 记录本身
        // 4) 删除 spaces.type 列
        migrationBuilder.Sql(@"
DO $$
DECLARE
    deleted_count integer;
    doomed text[] := ARRAY[
        '8b2f4a6e-0c3d-5b9f-2a1e-4d6c8f0b2d3e',
        '9c3a5b7f-1d4e-6c0a-3b2f-5e7d9a1c3e4f',
        'ad5e6c8f-2b3d-4a7e-9c0f-1d2b3e4f5a6b'
    ];
BEGIN
    CREATE TEMP TABLE doomed_lines (id text PRIMARY KEY) ON COMMIT DROP;
    CREATE TEMP TABLE doomed_nodes (id text PRIMARY KEY) ON COMMIT DROP;

    INSERT INTO doomed_lines
    SELECT id FROM lines WHERE space_id = ANY(doomed);

    -- 待删 nodes：三个空间根、空间树整棵子树、空间节点、线路及全部线路节点。
    INSERT INTO doomed_nodes SELECT unnest(doomed);
    WITH RECURSIVE doomed_tree AS (
        SELECT id FROM space_trees WHERE id = ANY(doomed)
        UNION ALL
        SELECT c.id FROM space_trees c JOIN doomed_tree p ON c.parent_id = p.id
    )
    INSERT INTO doomed_nodes SELECT id FROM doomed_tree ON CONFLICT DO NOTHING;
    INSERT INTO doomed_nodes
    SELECT id FROM space_nodes WHERE space_id = ANY(doomed) ON CONFLICT DO NOTHING;
    INSERT INTO doomed_nodes SELECT id FROM doomed_lines ON CONFLICT DO NOTHING;
    INSERT INTO doomed_nodes
    SELECT id FROM nodes WHERE line_id IN (SELECT id FROM doomed_lines) ON CONFLICT DO NOTHING;

    DELETE FROM edge_type_props WHERE space_id = ANY(doomed);
    DELETE FROM edges
    WHERE space_id = ANY(doomed)
       OR src_vid IN (SELECT id FROM doomed_nodes)
       OR dst_vid IN (SELECT id FROM doomed_nodes);
    DELETE FROM line_terminals
    WHERE line_id IN (SELECT id FROM doomed_lines)
       OR node_id IN (SELECT id FROM doomed_nodes);

    -- binding_id 可空：解除对待删绑定的 Restrict 引用，保留可独立存在的 EAV 树。
    UPDATE eav_tree_roots
    SET binding_id = NULL
    WHERE binding_id IN (
        SELECT binding_id FROM inode_entity
        WHERE inode_id IN (SELECT id FROM doomed_nodes));
    DELETE FROM inode_entity WHERE inode_id IN (SELECT id FROM doomed_nodes);

    DELETE FROM edge_types WHERE space_id = ANY(doomed);
    DELETE FROM tag_projections WHERE space_id = ANY(doomed);
    DELETE FROM space_nodes WHERE space_id = ANY(doomed);

    -- space_trees.parent_id 为 Restrict：逐层从叶到根删除，不能单语句同时删父子行。
    LOOP
        DELETE FROM space_trees t
        WHERE t.id IN (SELECT id FROM doomed_nodes)
          AND NOT EXISTS (
              SELECT 1 FROM space_trees c WHERE c.parent_id = t.id);
        GET DIAGNOSTICS deleted_count = ROW_COUNT;
        EXIT WHEN deleted_count = 0;
    END LOOP;

    DELETE FROM lines WHERE id IN (SELECT id FROM doomed_lines);

    -- 先删引用线路身份的线路节点，再删其余节点身份，满足 nodes.line_id 的 Restrict。
    DELETE FROM nodes WHERE line_id IN (SELECT id FROM doomed_lines);
    DELETE FROM nodes WHERE id IN (SELECT id FROM doomed_nodes);
    DELETE FROM spaces WHERE id = ANY(doomed);
END $$;

ALTER TABLE spaces DROP COLUMN IF EXISTS type;
");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "type",
            table: "spaces",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.UpdateData(
            table: "spaces",
            keyColumn: "id",
            keyValue: "7a1e3f5d-9b2c-4a8e-1f0d-3c5b7e9a1c2d",
            column: "type",
            value: "Dynamic");

        migrationBuilder.InsertData(
            table: "spaces",
            columns: new[] { "id", "description", "name", "type" },
            values: new object[,]
            {
                { "8b2f4a6e-0c3d-5b9f-2a1e-4d6c8f0b2d3e", "类型", "类型", "Type" },
                { "9c3a5b7f-1d4e-6c0a-3b2f-5e7d9a1c3e4f", "单位", "单位", "Unit" },
                { "ad5e6c8f-2b3d-4a7e-9c0f-1d2b3e4f5a6b", "知识库", "知识库", "Knowledge" }
            });
    }
}
