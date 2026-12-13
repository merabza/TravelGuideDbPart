using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TravelGuideCore.Application.Visits;
using TravelGuideCore.Domain.LocationModels;
using TravelGuideCore.Domain.MotorcycleModels;
using TravelGuideCore.Domain.VisitImages;
using TravelGuideCore.Domain.VisitModels;
using TravelGuideDbPart.Db;
using TravelGuideDbPart.Tests.TestInfrastructure;
using Xunit;

namespace TravelGuideDbPart.Tests.Visits;

// Every test runs in its own transaction on the fixture's SQL Server database and rolls it back in Dispose.
public sealed class VisitsCommandsTests : IClassFixture<SqlServerDatabaseFixture>, IDisposable
{
    private static readonly DateTime March = new(2026, 3, 5, 0, 0, 0, DateTimeKind.Unspecified);

    private readonly TravelGuideDbContext _context;
    private readonly VisitsCommands _sut;
    private readonly IDbContextTransaction _transaction;

    public VisitsCommandsTests(SqlServerDatabaseFixture fixture)
    {
        _context = fixture.NewContext();
        _transaction = _context.Database.BeginTransaction();
        _sut = new VisitsCommands(_context);
    }

    public void Dispose()
    {
        _transaction.Dispose();
        _context.Dispose();
    }

    [Fact]
    public void CreateVisit_SavesTheVisitAndReturnsItWithItsId()
    {
        // Arrange
        LocationModel location = AddLocation();
        MotorcycleModel motorcycle = AddMotorcycle();

        // Act
        VisitModel result = _sut.CreateVisit(location.LocationId, motorcycle.MotorcycleId, March, "sunny");

        // Assert
        VisitModel saved = _context.Visits.AsNoTracking().Single(s => s.VisitId == result.VisitId);
        Assert.True(result.VisitId > 0);
        Assert.Equal(location.LocationId, saved.LocationId);
        Assert.Equal(motorcycle.MotorcycleId, saved.MotorcycleId);
        Assert.Equal(March, saved.VisitDate);
        Assert.Equal("sunny", saved.Comment);
    }

    [Fact]
    public void CreateVisit_WithoutComment_SavesNull()
    {
        // Act
        VisitModel result = _sut.CreateVisit(AddLocation().LocationId, AddMotorcycle().MotorcycleId, March, null);

        // Assert
        Assert.Null(_context.Visits.AsNoTracking().Single(s => s.VisitId == result.VisitId).Comment);
    }

    [Fact]
    public void AddVisitImage_SavesTheFileNameForTheVisit()
    {
        // Arrange
        VisitModel visit = _sut.CreateVisit(AddLocation().LocationId, AddMotorcycle().MotorcycleId, March, null);

        // Act
        VisitImage result = _sut.AddVisitImage(visit.VisitId, "gergeti_1.jpg");

        // Assert
        VisitImage saved = _context.VisitImages.AsNoTracking().Single(s => s.VisitImageId == result.VisitImageId);
        Assert.True(result.VisitImageId > 0);
        Assert.Equal(visit.VisitId, saved.VisitId);
        Assert.Equal("gergeti_1.jpg", saved.FileName);
    }

    [Fact]
    public void AddVisitImage_WhenTheVisitAlreadyHasAnImageOfThatName_Throws()
    {
        // Arrange
        VisitModel visit = _sut.CreateVisit(AddLocation().LocationId, AddMotorcycle().MotorcycleId, March, null);
        _sut.AddVisitImage(visit.VisitId, "gergeti_1.jpg");

        // Act & Assert
        Assert.Throws<DbUpdateException>(() => _sut.AddVisitImage(visit.VisitId, "gergeti_1.jpg"));
    }

    private LocationModel AddLocation()
    {
        var location = new LocationModel { Latitude = 41.6, Longitude = 44.6 };
        _context.Locations.Add(location);
        _context.SaveChanges();
        return location;
    }

    private MotorcycleModel AddMotorcycle()
    {
        var motorcycle = new MotorcycleModel { MotorcycleKey = "Versys" };
        _context.Motorcycles.Add(motorcycle);
        _context.SaveChanges();
        return motorcycle;
    }
}
