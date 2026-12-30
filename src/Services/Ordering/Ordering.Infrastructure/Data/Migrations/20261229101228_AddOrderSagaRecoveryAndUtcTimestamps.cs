using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ordering.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderSagaRecoveryAndUtcTimestamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderSagas_State_NextAttemptAtUtc",
                table: "OrderSagas");

            migrationBuilder.Sql("""
                ALTER TABLE [OrderSagas] ADD
                    [CreatedAtUtc_Offset] datetimeoffset NULL,
                    [UpdatedAtUtc_Offset] datetimeoffset NULL,
                    [NextAttemptAtUtc_Offset] datetimeoffset NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE [OrderSagas]
                SET [CreatedAtUtc_Offset] = TODATETIMEOFFSET([CreatedAtUtc], '+00:00'),
                    [UpdatedAtUtc_Offset] = TODATETIMEOFFSET([UpdatedAtUtc], '+00:00'),
                    [NextAttemptAtUtc_Offset] = CASE WHEN [NextAttemptAtUtc] IS NULL THEN NULL
                        ELSE TODATETIMEOFFSET([NextAttemptAtUtc], '+00:00') END;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE [OrderSagas] DROP COLUMN [CreatedAtUtc], [UpdatedAtUtc], [NextAttemptAtUtc];
                """);

            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[CreatedAtUtc_Offset]', N'CreatedAtUtc', N'COLUMN';");
            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[UpdatedAtUtc_Offset]', N'UpdatedAtUtc', N'COLUMN';");
            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[NextAttemptAtUtc_Offset]', N'NextAttemptAtUtc', N'COLUMN';");
            migrationBuilder.Sql("ALTER TABLE [OrderSagas] ALTER COLUMN [CreatedAtUtc] datetimeoffset NOT NULL;");
            migrationBuilder.Sql("ALTER TABLE [OrderSagas] ALTER COLUMN [UpdatedAtUtc] datetimeoffset NOT NULL;");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RecoveredAtUtc",
                table: "OrderSagas",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecoveryState",
                table: "OrderSagas",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderSagas_State_NextAttemptAtUtc",
                table: "OrderSagas",
                columns: new[] { "State", "NextAttemptAtUtc" },
                unique: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderSagas_State_NextAttemptAtUtc",
                table: "OrderSagas");

            migrationBuilder.DropColumn(
                name: "RecoveredAtUtc",
                table: "OrderSagas");

            migrationBuilder.DropColumn(
                name: "RecoveryState",
                table: "OrderSagas");

            migrationBuilder.Sql("""
                ALTER TABLE [OrderSagas] ADD
                    [CreatedAtUtc_Offset] datetime2 NULL,
                    [UpdatedAtUtc_Offset] datetime2 NULL,
                    [NextAttemptAtUtc_Offset] datetime2 NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE [OrderSagas]
                SET [CreatedAtUtc_Offset] = CONVERT(datetime2, SWITCHOFFSET([CreatedAtUtc], '+00:00')),
                    [UpdatedAtUtc_Offset] = CONVERT(datetime2, SWITCHOFFSET([UpdatedAtUtc], '+00:00')),
                    [NextAttemptAtUtc_Offset] = CASE WHEN [NextAttemptAtUtc] IS NULL THEN NULL
                        ELSE CONVERT(datetime2, SWITCHOFFSET([NextAttemptAtUtc], '+00:00')) END;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE [OrderSagas] DROP COLUMN [CreatedAtUtc], [UpdatedAtUtc], [NextAttemptAtUtc];
                """);

            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[CreatedAtUtc_Offset]', N'CreatedAtUtc', N'COLUMN';");
            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[UpdatedAtUtc_Offset]', N'UpdatedAtUtc', N'COLUMN';");
            migrationBuilder.Sql("EXEC sp_rename N'[dbo].[OrderSagas].[NextAttemptAtUtc_Offset]', N'NextAttemptAtUtc', N'COLUMN';");
            migrationBuilder.Sql("ALTER TABLE [OrderSagas] ALTER COLUMN [CreatedAtUtc] datetime2 NOT NULL;");
            migrationBuilder.Sql("ALTER TABLE [OrderSagas] ALTER COLUMN [UpdatedAtUtc] datetime2 NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_OrderSagas_State_NextAttemptAtUtc",
                table: "OrderSagas",
                columns: new[] { "State", "NextAttemptAtUtc" },
                unique: false);
        }
    }
}
