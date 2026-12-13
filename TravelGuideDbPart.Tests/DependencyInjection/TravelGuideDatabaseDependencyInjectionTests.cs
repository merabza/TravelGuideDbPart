using System;
using System.Collections.Generic;
using BackendCarcass.Application;
using BackendCarcass.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Serilog;
using SystemTools.Domain.Abstractions;
using SystemTools.SharedKernel;
using SystemTools.SystemToolsShared;
using TravelGuideCore.Application.Abstractions;
using TravelGuideDbPart.Db;
using TravelGuideDbPart.Db.DependencyInjection;
using Xunit;

namespace TravelGuideDbPart.Tests.DependencyInjection;

// Nothing here connects to a database: the contexts are only registered and constructed.
public sealed class TravelGuideDatabaseDependencyInjectionTests
{
    private const string ConnectionString =
        "Server=(local);Database=TravelGuideDbPartDiTests;Integrated Security=true;TrustServerCertificate=true";

    [Fact]
    public void AddTravelGuideDatabase_RegistersBothContextsAndTheCarcassServicesAsScoped()
    {
        var services = new ServiceCollection();

        IServiceCollection returned = services.AddTravelGuideDatabase(null, null, ConnectionString);

        Assert.Same(services, returned);
        AssertScoped(services, typeof(TravelGuideDbContext));
        AssertScoped(services, typeof(CarcassDbContext));
        AssertScoped(services, typeof(ICarcassApplicationDbContext));
        AssertScoped(services, typeof(ITravelGuideApplicationDbContext));
        AssertScoped(services, typeof(IDomainEventsDispatcher), typeof(DomainEventsDispatcher));
        AssertScoped(services, typeof(IUnitOfWork), typeof(TravelGuideUnitOfWork));
        AssertScoped(services, typeof(IDatabaseAbstraction), typeof(TravelGuideDatabaseAbstractionRepository));
    }

    // Carcass' services and the TravelGuide queries must work on one context per request
    [Fact]
    public void AddTravelGuideDatabase_ForwardsBothContextInterfacesToTheSameTravelGuideContext()
    {
        var services = new ServiceCollection();
        services.AddTravelGuideDatabase(null, null, ConnectionString);

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();
        var travelGuideContext = scope.ServiceProvider.GetRequiredService<ITravelGuideApplicationDbContext>();
        var carcassContext = scope.ServiceProvider.GetRequiredService<ICarcassApplicationDbContext>();

        Assert.IsType<TravelGuideDbContext>(travelGuideContext);
        Assert.Same(travelGuideContext, carcassContext);
        Assert.Same(travelGuideContext, scope.ServiceProvider.GetRequiredService<TravelGuideDbContext>());
    }

    [Fact]
    public void AddTravelGuideDatabase_ReadsTheConnectionStringFromTheConfiguration()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [TravelGuideDatabaseDependencyInjection.ConnectionStringConfigurationKey] = ConnectionString
            }).Build();
        var services = new ServiceCollection();

        services.AddTravelGuideDatabase(null, configuration);

        AssertScoped(services, typeof(TravelGuideDbContext));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddTravelGuideDatabase_WithoutAConnectionString_RegistersNothing(string? connectionString)
    {
        var services = new ServiceCollection();

        services.AddTravelGuideDatabase(null, null, connectionString);

        Assert.Empty(services);
    }

    [Fact]
    public void AddTravelGuideDatabase_WithAnInvalidConnectionString_Throws()
    {
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            services.AddTravelGuideDatabase(null, null, "this is not a connection string"));

        Assert.Contains(TravelGuideDatabaseDependencyInjection.ConnectionStringConfigurationKey, exception.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AddTravelGuideDatabase_LogsTheStartAndTheEnd()
    {
        var logger = new Mock<ILogger>();

        new ServiceCollection().AddTravelGuideDatabase(logger.Object, null, ConnectionString);

        logger.Verify(l => l.Information("{MethodName} Started", "AddTravelGuideDatabase"), Times.Once);
        logger.Verify(l => l.Information("{MethodName} Finished", "AddTravelGuideDatabase"), Times.Once);
    }

    private static void AssertScoped(ServiceCollection services, Type serviceType, Type? implementationType = null)
    {
        Assert.Contains(services,
            descriptor => descriptor.ServiceType == serviceType && descriptor.Lifetime == ServiceLifetime.Scoped &&
                          (implementationType is null || descriptor.ImplementationType == implementationType));
    }
}
