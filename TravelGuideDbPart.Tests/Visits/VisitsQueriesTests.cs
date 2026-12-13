using System;
using System.Collections.Generic;
using System.Linq;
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
public sealed class VisitsQueriesTests : IClassFixture<SqlServerDatabaseFixture>, IDisposable
{
    private static readonly DateTime January = new(2026, 1, 10, 0, 0, 0, DateTimeKind.Unspecified);
    private static readonly DateTime March = new(2026, 3, 5, 0, 0, 0, DateTimeKind.Unspecified);

    private readonly TravelGuideDbContext _context;
    private readonly VisitsQueries _sut;
    private readonly IDbContextTransaction _transaction;

    public VisitsQueriesTests(SqlServerDatabaseFixture fixture)
    {
        _context = fixture.NewContext();
        _transaction = _context.Database.BeginTransaction();
        _sut = new VisitsQueries(_context);
    }

    public void Dispose()
    {
        _transaction.Dispose();
        _context.Dispose();
    }

    [Fact]
    public void GetMotorcycles_ReturnsAllMotorcyclesOrderedByKey()
    {
        // Arrange
        AddMotorcycle("Versys");
        AddMotorcycle("Africa Twin");
        AddMotorcycle("Tenere");
        string[] expected = ["Africa Twin", "Tenere", "Versys"];

        // Act
        List<MotorcycleModel> result = _sut.GetMotorcycles();

        // Assert
        Assert.Equal(expected, result.Select(s => s.MotorcycleKey));
    }

    [Fact]
    public void GetVisitsByLocationId_ReturnsTheVisitsOfTheLocationNewestFirst()
    {
        // Arrange
        LocationModel location = AddLocation(41.6, 44.6);
        LocationModel otherLocation = AddLocation(41.7, 44.7);
        MotorcycleModel motorcycle = AddMotorcycle("Versys");
        VisitModel januaryVisit = AddVisit(location, motorcycle, January);
        VisitModel firstMarchVisit = AddVisit(location, motorcycle, March);
        VisitModel secondMarchVisit = AddVisit(location, motorcycle, March);
        AddVisit(otherLocation, motorcycle, March);
        int[] expected = [secondMarchVisit.VisitId, firstMarchVisit.VisitId, januaryVisit.VisitId];

        // Act
        List<VisitModel> result = _sut.GetVisitsByLocationId(location.LocationId);

        // Assert
        Assert.Equal(expected, result.Select(s => s.VisitId));
    }

    [Fact]
    public void GetVisitsByLocationId_LoadsTheImagesOfTheVisits()
    {
        // Arrange
        LocationModel location = AddLocation(41.6, 44.6);
        VisitModel visit = AddVisit(location, AddMotorcycle("Versys"), March, "sunny");
        AddImage(visit, "gergeti_1.jpg");
        AddImage(visit, "gergeti_2.jpg");
        string[] expected = ["gergeti_1.jpg", "gergeti_2.jpg"];

        // Act
        VisitModel result = Assert.Single(_sut.GetVisitsByLocationId(location.LocationId));

        // Assert
        Assert.Equal("sunny", result.Comment);
        Assert.Equal(expected, result.Images.Select(s => s.FileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GetVisitsByLocationId_WhenTheLocationHasNoVisits_ReturnsEmptyList()
    {
        // Arrange
        LocationModel location = AddLocation(41.6, 44.6);

        // Act
        List<VisitModel> result = _sut.GetVisitsByLocationId(location.LocationId);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void LocationExists_IsTrueOnlyForAnExistingLocation()
    {
        // Arrange
        LocationModel location = AddLocation(41.6, 44.6);

        // Act & Assert
        Assert.True(_sut.LocationExists(location.LocationId));
        Assert.False(_sut.LocationExists(-1));
    }

    [Fact]
    public void MotorcycleExists_IsTrueOnlyForAnExistingMotorcycle()
    {
        // Arrange
        MotorcycleModel motorcycle = AddMotorcycle("Versys");

        // Act & Assert
        Assert.True(_sut.MotorcycleExists(motorcycle.MotorcycleId));
        Assert.False(_sut.MotorcycleExists(-1));
    }

    [Fact]
    public void VisitExists_IsTrueOnlyForAnExistingVisit()
    {
        // Arrange
        VisitModel visit = AddVisit(AddLocation(41.6, 44.6), AddMotorcycle("Versys"), March);

        // Act & Assert
        Assert.True(_sut.VisitExists(visit.VisitId));
        Assert.False(_sut.VisitExists(-1));
    }

    [Fact]
    public void GetVisitImage_ReturnsTheImageOfTheVisit()
    {
        // Arrange
        VisitModel visit = AddVisit(AddLocation(41.6, 44.6), AddMotorcycle("Versys"), March);
        VisitImage image = AddImage(visit, "gergeti_1.jpg");

        // Act
        VisitImage? result = _sut.GetVisitImage(visit.VisitId, image.VisitImageId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("gergeti_1.jpg", result.FileName);
    }

    [Fact]
    public void GetVisitImage_WhenTheImageBelongsToAnotherVisit_ReturnsNull()
    {
        // Arrange
        LocationModel location = AddLocation(41.6, 44.6);
        MotorcycleModel motorcycle = AddMotorcycle("Versys");
        VisitModel visit = AddVisit(location, motorcycle, March);
        VisitModel otherVisit = AddVisit(location, motorcycle, January);
        VisitImage otherVisitImage = AddImage(otherVisit, "gergeti_1.jpg");

        // Act
        VisitImage? result = _sut.GetVisitImage(visit.VisitId, otherVisitImage.VisitImageId);

        // Assert
        Assert.Null(result);
    }

    private LocationModel AddLocation(double latitude, double longitude)
    {
        var location = new LocationModel { Latitude = latitude, Longitude = longitude };
        _context.Locations.Add(location);
        _context.SaveChanges();
        return location;
    }

    private MotorcycleModel AddMotorcycle(string key)
    {
        var motorcycle = new MotorcycleModel { MotorcycleKey = key };
        _context.Motorcycles.Add(motorcycle);
        _context.SaveChanges();
        return motorcycle;
    }

    private VisitModel AddVisit(LocationModel location, MotorcycleModel motorcycle, DateTime visitDate,
        string? comment = null)
    {
        var visit = new VisitModel
        {
            LocationId = location.LocationId,
            MotorcycleId = motorcycle.MotorcycleId,
            VisitDate = visitDate,
            Comment = comment
        };
        _context.Visits.Add(visit);
        _context.SaveChanges();
        return visit;
    }

    private VisitImage AddImage(VisitModel visit, string fileName)
    {
        var image = new VisitImage { VisitId = visit.VisitId, FileName = fileName };
        _context.VisitImages.Add(image);
        _context.SaveChanges();
        return image;
    }
}
