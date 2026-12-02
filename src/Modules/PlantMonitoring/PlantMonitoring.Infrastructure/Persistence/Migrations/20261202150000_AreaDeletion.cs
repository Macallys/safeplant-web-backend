using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlantMonitoring.Infrastructure.Persistence.Migrations;

public partial class AreaDeletion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "is_deleted", schema: "public",
            table: "industrial_areas", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.Sql("""
            DROP INDEX public.ix_industrial_areas_lower_name;
            CREATE UNIQUE INDEX ix_industrial_areas_lower_name
            ON public.industrial_areas (lower(name)) WHERE NOT is_deleted;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX public.ix_industrial_areas_lower_name;
            CREATE UNIQUE INDEX ix_industrial_areas_lower_name ON public.industrial_areas (lower(name));
            """);
        migrationBuilder.DropColumn(name: "is_deleted", schema: "public", table: "industrial_areas");
    }
}
