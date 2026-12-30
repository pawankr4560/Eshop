using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Ordering.Domain.Entities;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Migrations;
using Xunit;

namespace Ordering.UnitTests.Infrastructure;

public sealed class OrderingSagaMigrationTests
{
    private const string SagaStateRetryIndexName = "IX_OrderSagas_State_NextAttemptAtUtc";

    [Fact]
    public void CurrentSagaModel_DeclaresExpectedStateRetryIndex()
    {
        var options = new DbContextOptionsBuilder<OrderingDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        using var context = new OrderingDbContext(options);

        var sagaEntity = context.Model.FindEntityType(typeof(OrderSaga));
        Assert.NotNull(sagaEntity);
        var index = Assert.Single(sagaEntity.GetIndexes(), candidate =>
            candidate.GetDatabaseName() == SagaStateRetryIndexName);

        Assert.Equal(new[] { "State", "NextAttemptAtUtc" }, index.Properties.Select(property => property.Name));
        Assert.False(index.IsUnique);
        Assert.Null(index.GetFilter());
    }

    [Fact]
    public void RecoveryMigration_Up_RecreatesExpectedStateRetryIndex()
    {
        var migration = new AddOrderSagaRecoveryAndUtcTimestamps();
        var index = Assert.Single(migration.UpOperations.OfType<CreateIndexOperation>(), operation =>
            operation.Name == SagaStateRetryIndexName);

        AssertExpectedIndex(index);
    }

    [Fact]
    public void RecoveryMigration_Up_UsesSeparateOrderedSqlOperationsForTimestampConversion()
    {
        var migration = new AddOrderSagaRecoveryAndUtcTimestamps();
        var operations = migration.UpOperations;
        var sql = operations.OfType<SqlOperation>().ToArray();

        Assert.Equal(12, operations.Count);
        Assert.IsType<DropIndexOperation>(operations[0]);
        Assert.Equal(8, sql.Length);
        Assert.Collection(
            operations.Skip(1).Take(8),
            operation => Assert.Same(sql[0], operation),
            operation => Assert.Same(sql[1], operation),
            operation => Assert.Same(sql[2], operation),
            operation => Assert.Same(sql[3], operation),
            operation => Assert.Same(sql[4], operation),
            operation => Assert.Same(sql[5], operation),
            operation => Assert.Same(sql[6], operation),
            operation => Assert.Same(sql[7], operation));
        Assert.IsType<AddColumnOperation>(operations[9]);
        Assert.IsType<AddColumnOperation>(operations[10]);
        AssertExpectedIndex(Assert.IsType<CreateIndexOperation>(operations[11]));

        Assert.Contains("[CreatedAtUtc_Offset] datetimeoffset NULL", sql[0].Sql);
        Assert.Contains("[UpdatedAtUtc_Offset] datetimeoffset NULL", sql[0].Sql);
        Assert.Contains("[NextAttemptAtUtc_Offset] datetimeoffset NULL", sql[0].Sql);
        Assert.DoesNotContain("UPDATE", sql[0].Sql);

        Assert.Contains("TODATETIMEOFFSET([CreatedAtUtc], '+00:00')", sql[1].Sql);
        Assert.Contains("TODATETIMEOFFSET([UpdatedAtUtc], '+00:00')", sql[1].Sql);
        Assert.Contains("CASE WHEN [NextAttemptAtUtc] IS NULL THEN NULL", sql[1].Sql);
        Assert.Contains("TODATETIMEOFFSET([NextAttemptAtUtc], '+00:00')", sql[1].Sql);
        Assert.DoesNotContain("DROP COLUMN", sql[1].Sql);

        Assert.Contains("DROP COLUMN [CreatedAtUtc], [UpdatedAtUtc], [NextAttemptAtUtc]", sql[2].Sql);
        Assert.Contains("CreatedAtUtc_Offset", sql[3].Sql);
        Assert.Contains("UpdatedAtUtc_Offset", sql[4].Sql);
        Assert.Contains("NextAttemptAtUtc_Offset", sql[5].Sql);
        Assert.Contains("ALTER COLUMN [CreatedAtUtc] datetimeoffset NOT NULL", sql[6].Sql);
        Assert.Contains("ALTER COLUMN [UpdatedAtUtc] datetimeoffset NOT NULL", sql[7].Sql);

        var recoveredAt = Assert.Single(operations.OfType<AddColumnOperation>(), operation =>
            operation.Name == "RecoveredAtUtc");
        var recoveryState = Assert.Single(operations.OfType<AddColumnOperation>(), operation =>
            operation.Name == "RecoveryState");
        Assert.True(recoveredAt.IsNullable);
        Assert.True(recoveryState.IsNullable);
        Assert.All(operations, operation =>
            Assert.True(operation is DropIndexOperation or SqlOperation or AddColumnOperation or CreateIndexOperation));
        Assert.All(operations.OfType<AddColumnOperation>(), operation => Assert.Equal("OrderSagas", operation.Table));
    }

    [Fact]
    public void RecoveryMigration_Down_RestoresExpectedStateRetryIndex()
    {
        var migration = new AddOrderSagaRecoveryAndUtcTimestamps();
        var droppedIndex = Assert.Single(migration.DownOperations.OfType<DropIndexOperation>(), operation =>
            operation.Name == SagaStateRetryIndexName);
        var restoredIndex = Assert.Single(migration.DownOperations.OfType<CreateIndexOperation>(), operation =>
            operation.Name == SagaStateRetryIndexName);

        Assert.Equal("OrderSagas", droppedIndex.Table);
        AssertExpectedIndex(restoredIndex);
    }

    [Fact]
    public void RecoveryMigration_Down_UsesSeparateOrderedSqlOperationsAndPreservesNullableTimestamp()
    {
        var migration = new AddOrderSagaRecoveryAndUtcTimestamps();
        var operations = migration.DownOperations;
        var sql = operations.OfType<SqlOperation>().ToArray();

        Assert.Equal(12, operations.Count);
        Assert.IsType<DropIndexOperation>(operations[0]);
        Assert.IsType<DropColumnOperation>(operations[1]);
        Assert.IsType<DropColumnOperation>(operations[2]);
        Assert.Equal(8, sql.Length);
        AssertExpectedIndex(Assert.IsType<CreateIndexOperation>(operations[11]));

        Assert.Contains("[CreatedAtUtc_Offset] datetime2 NULL", sql[0].Sql);
        Assert.Contains("[UpdatedAtUtc_Offset] datetime2 NULL", sql[0].Sql);
        Assert.Contains("[NextAttemptAtUtc_Offset] datetime2 NULL", sql[0].Sql);
        Assert.DoesNotContain("UPDATE", sql[0].Sql);

        Assert.Contains("CONVERT(datetime2, SWITCHOFFSET([CreatedAtUtc], '+00:00'))", sql[1].Sql);
        Assert.Contains("CONVERT(datetime2, SWITCHOFFSET([UpdatedAtUtc], '+00:00'))", sql[1].Sql);
        Assert.Contains("CASE WHEN [NextAttemptAtUtc] IS NULL THEN NULL", sql[1].Sql);
        Assert.Contains("CONVERT(datetime2, SWITCHOFFSET([NextAttemptAtUtc], '+00:00'))", sql[1].Sql);
        Assert.DoesNotContain("DROP COLUMN", sql[1].Sql);

        Assert.Contains("DROP COLUMN [CreatedAtUtc], [UpdatedAtUtc], [NextAttemptAtUtc]", sql[2].Sql);
        Assert.Contains("CreatedAtUtc_Offset", sql[3].Sql);
        Assert.Contains("UpdatedAtUtc_Offset", sql[4].Sql);
        Assert.Contains("NextAttemptAtUtc_Offset", sql[5].Sql);
        Assert.Contains("ALTER COLUMN [CreatedAtUtc] datetime2 NOT NULL", sql[6].Sql);
        Assert.Contains("ALTER COLUMN [UpdatedAtUtc] datetime2 NOT NULL", sql[7].Sql);

        Assert.All(operations, operation =>
            Assert.True(operation is DropIndexOperation or DropColumnOperation or SqlOperation or CreateIndexOperation));
        Assert.All(operations.OfType<DropColumnOperation>(), operation => Assert.Equal("OrderSagas", operation.Table));
    }

    private static void AssertExpectedIndex(CreateIndexOperation index)
    {
        Assert.Equal(SagaStateRetryIndexName, index.Name);
        Assert.Equal("OrderSagas", index.Table);
        Assert.Equal(new[] { "State", "NextAttemptAtUtc" }, index.Columns);
        Assert.False(index.IsUnique);
        Assert.Null(index.Filter);
    }
}
