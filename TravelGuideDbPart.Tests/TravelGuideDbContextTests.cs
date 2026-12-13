using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using SystemTools.SharedKernel;
using TravelGuideCore.Domain.MinDistanceTimeModels;
using TravelGuideCore.Domain.VisitModels;
using TravelGuideDbPart.Db;
using Xunit;

namespace TravelGuideDbPart.Tests;

// The context runs on an in-memory SQLite database: the connection stays open while the test object lives, so
// every context created by the test sees the same schema and data.
public sealed class TravelGuideDbContextTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:;Foreign Keys=True");

    public TravelGuideDbContextTests()
    {
        _connection.Open();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    // Without service provider caching every context builds its own model, so OnModelCreating and
    // ConfigureConventions run for each test instead of once per process.
    private DbContextOptions<TravelGuideDbContext> CreateOptions(int commandTimeout = 30)
    {
        return new DbContextOptionsBuilder<TravelGuideDbContext>()
            .UseSqlite(_connection, sqlite => sqlite.CommandTimeout(commandTimeout))
            .EnableServiceProviderCaching(false).Options;
    }

    private TravelGuideDbContext CreateDatabase(IDomainEventsDispatcher? dispatcher = null)
    {
        var context = new TravelGuideDbContext(CreateOptions(), dispatcher ?? Mock.Of<IDomainEventsDispatcher>());
        context.Database.EnsureCreated();
        return context;
    }

    [Fact]
    public void DiConstructor_KeepsTheConfiguredProvider()
    {
        // Act
        using var context = new TravelGuideDbContext(CreateOptions(), Mock.Of<IDomainEventsDispatcher>());

        // Assert
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", context.Database.ProviderName);
    }

    [Fact]
    public void DiConstructor_KeepsTheProviderOptions()
    {
        // Act
        using var context = new TravelGuideDbContext(CreateOptions(77), Mock.Of<IDomainEventsDispatcher>());

        // Assert
        Assert.Equal(77, context.Database.GetCommandTimeout());
    }

    [Fact]
    public async Task DiConstructor_PassesTheDispatcherToTheCarcassContext()
    {
        // Arrange
        var dispatcher = new Mock<IDomainEventsDispatcher>();
        await using TravelGuideDbContext context = CreateDatabase(dispatcher.Object);
        context.MinDistanceTimes.Add(new MinDistanceTimeModel { MinDistanceTime = TimeSpan.FromHours(1) });

        // Act
        await context.SaveChangesAsync();

        // Assert
        dispatcher.Verify(d => d.DispatchAsync(It.IsAny<IEnumerable<IDomainEvent>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void DesignTimeConstructor_UsesTheGivenOptions()
    {
        // Act
        using var context = new TravelGuideDbContext(CreateOptions(55), true);

        // Assert
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", context.Database.ProviderName);
        Assert.Equal(55, context.Database.GetCommandTimeout());
    }

    [Fact]
    public void DesignTimeConstructor_CreatesAWorkingContext()
    {
        // Arrange
        using var context = new TravelGuideDbContext(CreateOptions(), true);
        context.Database.EnsureCreated();
        context.MinDistanceTimes.Add(new MinDistanceTimeModel { MinDistanceTime = TimeSpan.FromHours(2) });

        // Act
        int saved = context.SaveChanges();

        // Assert
        Assert.Equal(1, saved);
        Assert.Equal(TimeSpan.FromHours(2), context.MinDistanceTimes.AsNoTracking().Single().MinDistanceTime);
    }

    [Fact]
    public void Model_ContainsTheCarcassTablesWithTheirConfiguration()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();

        // Act
        IEntityType? users = context.Model.GetEntityTypes().SingleOrDefault(e => e.GetTableName() == "Users");

        // Assert
        Assert.NotNull(users);
        Assert.Contains(users.GetIndexes(),
            index => index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(["NormalizedUserName"]));
    }

    [Fact]
    public void Model_ContainsTheTravelGuideTablesWithTheirConfiguration()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();

        // Act
        IEntityType? minDistanceTimes = context.Model.FindEntityType(typeof(MinDistanceTimeModel));

        // Assert
        Assert.NotNull(minDistanceTimes);
        Assert.Equal("MinDistanceTimes", minDistanceTimes.GetTableName());
        Assert.Contains(minDistanceTimes.GetIndexes(),
            index => index.IsUnique &&
                     index.Properties.Select(p => p.Name).SequenceEqual([nameof(MinDistanceTimeModel.MinDistanceTime)]));
    }

    [Fact]
    public void Model_AppliesTheDefaultConventionToDateTimeColumns()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();

        // Act
        string? columnType = context.Model.FindEntityType(typeof(VisitModel))!
            .FindProperty(nameof(VisitModel.VisitDate))!.GetColumnType();

        // Assert
        Assert.Equal("datetime", columnType);
    }

    [Fact]
    public void BeginTransaction_StartsTheContextTransaction()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();

        // Act
        using IDbContextTransaction transaction = context.BeginTransaction();

        // Assert
        Assert.Same(transaction, context.Database.CurrentTransaction);
    }

    [Fact]
    public void BeginTransaction_RollbackDiscardsTheSavedChanges()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();
        using (IDbContextTransaction transaction = context.BeginTransaction())
        {
            context.MinDistanceTimes.Add(new MinDistanceTimeModel { MinDistanceTime = TimeSpan.FromHours(3) });
            context.SaveChanges();

            // Act
            transaction.Rollback();
        }

        // Assert
        Assert.Empty(context.MinDistanceTimes.AsNoTracking());
    }

    [Fact]
    public void DbSets_QueryTheirTables()
    {
        // Arrange
        using TravelGuideDbContext context = CreateDatabase();

        // Act & Assert
        Assert.Empty(context.Tasks);
        Assert.Empty(context.TaskStartPoints);
        Assert.Empty(context.Places);
        Assert.Empty(context.Months);
        Assert.Empty(context.Categories);
        Assert.Empty(context.Tags);
        Assert.Empty(context.PlacesByBestSeasons);
        Assert.Empty(context.PlacesByCategories);
        Assert.Empty(context.PlacesByTags);
        Assert.Empty(context.Locations);
        Assert.Empty(context.PlacesByLocations);
        Assert.Empty(context.FromPoints);
        Assert.Empty(context.DistanceByPlaces);
        Assert.Empty(context.Regions);
        Assert.Empty(context.Municipalities);
        Assert.Empty(context.Motorcycles);
        Assert.Empty(context.UrlGraphNodes);
        Assert.Empty(context.Urls);
        Assert.Empty(context.Visits);
        Assert.Empty(context.VisitImages);
        Assert.Empty(context.RouteDistances);
        Assert.Empty(context.MinDistanceTimes);
    }
}
