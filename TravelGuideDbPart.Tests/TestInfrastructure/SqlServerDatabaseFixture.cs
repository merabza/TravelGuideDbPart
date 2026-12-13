using System;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Moq;
using SystemTools.SharedKernel;
using TravelGuideDbPart.Db;

namespace TravelGuideDbPart.Tests.TestInfrastructure;

// A throwaway database on the local SQL Server, created from the real TravelGuideDbContext model and dropped when
// the test class is done. SQLite cannot be used here: it neither compares nor orders TimeSpan columns, which the
// road time filters and orderings need. Each test works inside its own transaction and rolls it back.
public sealed class SqlServerDatabaseFixture : IDisposable
{
    private const string ServerConnectionString =
        "Server=(local);Integrated Security=true;TrustServerCertificate=true";

    private readonly DbContextOptions<TravelGuideDbContext> _options;

    public SqlServerDatabaseFixture()
    {
        var connectionStringBuilder = new SqlConnectionStringBuilder(ServerConnectionString)
        {
            InitialCatalog = $"TravelGuideDbPartTests_{Guid.NewGuid():N}"
        };
        _options = new DbContextOptionsBuilder<TravelGuideDbContext>()
            .UseSqlServer(connectionStringBuilder.ConnectionString).Options;

        using TravelGuideDbContext context = NewContext();
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        using TravelGuideDbContext context = NewContext();
        context.Database.EnsureDeleted();
    }

    public TravelGuideDbContext NewContext()
    {
        return new TravelGuideDbContext(_options, Mock.Of<IDomainEventsDispatcher>());
    }
}
