using System;
using BackendCarcass.Application;
using BackendCarcass.Database;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using SystemTools.Domain.Abstractions;
using SystemTools.SharedKernel;
using SystemTools.SystemToolsShared;
using TravelGuideCore.Application.Abstractions;

namespace TravelGuideDbPart.Db.DependencyInjection;

//ვებ-აპის (AppTravelGuide) ბაზა: TravelGuide-ის კონტექსტი, რომელიც კარკასის კონტექსტიცაა (მომხმარებლები, როლები,
//მენიუ), და კარკასის სერვისები, რომლებსაც ის სჭირდება. CLI ბაზას თავისი პარამეტრების ფაილიდან რეგისტრირებს
// ReSharper disable once UnusedType.Global
public static class TravelGuideDatabaseDependencyInjection
{
    public const string ConnectionStringConfigurationKey = "Data:TravelGuideDatabase:ConnectionString";

    public static IServiceCollection AddTravelGuideDatabase(this IServiceCollection services, ILogger? debugLogger,
        IConfiguration? configuration, string? conStr = null)
    {
        debugLogger?.Information("{MethodName} Started", nameof(AddTravelGuideDatabase));

        string? connectionString = conStr ?? configuration?[ConnectionStringConfigurationKey];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.WriteLine($"parameter {ConnectionStringConfigurationKey} is empty");
            return services;
        }

        try
        {
            _ = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException(
                $"parameter {ConnectionStringConfigurationKey} is not a valid connection string: {e.Message}", e);
        }

        services.AddDbContext<CarcassDbContext>(options => options.UseSqlServer(connectionString));
        services.AddDbContext<TravelGuideDbContext>(options => options.UseSqlServer(connectionString));

        services.AddScoped<IDomainEventsDispatcher, DomainEventsDispatcher>();
        services.AddScoped<ICarcassApplicationDbContext>(sp => sp.GetRequiredService<TravelGuideDbContext>());
        services.AddScoped<ITravelGuideApplicationDbContext>(sp => sp.GetRequiredService<TravelGuideDbContext>());

        services.AddScoped<IUnitOfWork, TravelGuideUnitOfWork>();
        services.AddScoped<IDatabaseAbstraction, TravelGuideDatabaseAbstractionRepository>();

        debugLogger?.Information("{MethodName} Finished", nameof(AddTravelGuideDatabase));

        return services;
    }
}
