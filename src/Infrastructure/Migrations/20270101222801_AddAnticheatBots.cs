using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SauceNAO.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAnticheatBots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "anticheat_bots",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "integer", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    group_id = table.Column<int>(type: "integer", nullable: false),
                    bot_user_id = table.Column<long>(type: "bigint", nullable: true),
                    bot_username = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false,
                        defaultValueSql: "now()"
                    ),
                    updated_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false,
                        defaultValueSql: "now()"
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anticheat_bots", x => x.id);
                    table.ForeignKey(
                        name: "fk_anticheat_bots_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_anticheat_bots_group_id_bot_user_id",
                table: "anticheat_bots",
                columns: new[] { "group_id", "bot_user_id" }
            );

            migrationBuilder.CreateIndex(
                name: "ix_anticheat_bots_group_id_bot_username",
                table: "anticheat_bots",
                columns: new[] { "group_id", "bot_username" },
                unique: true
            );

            migrationBuilder.Sql(
                @"CREATE TRIGGER ""update_anticheat_bots_timestamp""
                    BEFORE INSERT OR UPDATE
                    ON ""anticheat_bots""
                    FOR EACH ROW
                    EXECUTE FUNCTION ""update_timestamp""();"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                @"DROP TRIGGER IF EXISTS ""update_anticheat_bots_timestamp"" ON ""anticheat_bots"";"
            );

            migrationBuilder.DropTable(name: "anticheat_bots");
        }
    }
}
