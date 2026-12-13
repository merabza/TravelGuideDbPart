using System;
using System.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TravelGuideCore.Domain.LocationModels;
using TravelGuideCore.Domain.MotorcycleModels;
using TravelGuideCore.Domain.VisitImages;
using TravelGuideCore.Domain.VisitModels;
using TravelGuideDbPart.Db;
using TravelGuideDbPart.Tests.TestInfrastructure;
using Xunit;

namespace TravelGuideDbPart.Tests.Configurations;

// The foreign keys are checked on SQL Server, the production provider, where Restrict becomes NO ACTION. Every test
// runs in its own transaction on the fixture's database and rolls it back in Dispose. The change tracker is cleared
// before a row is loaded and removed, so EF knows nothing of its visits or images and the database alone decides.
public sealed class VisitModelConfigurationTests : IClassFixture<SqlServerDatabaseFixture>, IDisposable
{
    // "The DELETE statement conflicted with the REFERENCE constraint"
    private const int ForeignKeyViolation = 547;

    private readonly TravelGuideDbContext _context;
    private readonly IDbContextTransaction _transaction;

    public VisitModelConfigurationTests(SqlServerDatabaseFixture fixture)
    {
        _context = fixture.NewContext();
        _transaction = _context.Database.BeginTransaction();
    }

    public void Dispose()
    {
        _transaction.Dispose();
        _context.Dispose();
    }

    private LocationModel AddLocation()
    {
        var location = new LocationModel { Latitude = 41.7, Longitude = 44.8 };
        _context.Locations.Add(location);
        _context.SaveChanges();
        return location;
    }

    private MotorcycleModel AddMotorcycle(string motorcycleKey)
    {
        var motorcycle = new MotorcycleModel { MotorcycleKey = motorcycleKey };
        _context.Motorcycles.Add(motorcycle);
        _context.SaveChanges();
        return motorcycle;
    }

    private VisitModel AddVisit(LocationModel location, MotorcycleModel motorcycle)
    {
        var visit = new VisitModel
        {
            LocationId = location.LocationId,
            MotorcycleId = motorcycle.MotorcycleId,
            VisitDate = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Unspecified)
        };
        _context.Visits.Add(visit);
        _context.SaveChanges();
        return visit;
    }

    private void AssertRefusedByTheForeignKey()
    {
        DbUpdateException exception = Assert.Throws<DbUpdateException>(() => _context.SaveChanges());
        Assert.Equal(ForeignKeyViolation, Assert.IsType<SqlException>(exception.InnerException).Number);
    }

    [Fact]
    public void DeleteMotorcycle_WithVisits_IsRefusedAndTheVisitsStay()
    {
        // Arrange
        MotorcycleModel motorcycle = AddMotorcycle("visited");
        AddVisit(AddLocation(), motorcycle);
        _context.ChangeTracker.Clear();
        _context.Motorcycles.Remove(_context.Motorcycles.Single(m => m.MotorcycleId == motorcycle.MotorcycleId));

        // Act & Assert
        AssertRefusedByTheForeignKey();
        Assert.Single(_context.Visits.AsNoTracking().Where(v => v.MotorcycleId == motorcycle.MotorcycleId));
    }

    [Fact]
    public void DeleteLocation_WithVisits_IsRefusedAndTheVisitsStay()
    {
        // Arrange
        LocationModel location = AddLocation();
        AddVisit(location, AddMotorcycle("any"));
        _context.ChangeTracker.Clear();
        _context.Locations.Remove(_context.Locations.Single(l => l.LocationId == location.LocationId));

        // Act & Assert
        AssertRefusedByTheForeignKey();
        Assert.Single(_context.Visits.AsNoTracking().Where(v => v.LocationId == location.LocationId));
    }

    [Fact]
    public void DeleteMotorcycle_WithoutVisits_Succeeds()
    {
        // Arrange
        MotorcycleModel motorcycle = AddMotorcycle("unused");
        _context.ChangeTracker.Clear();
        _context.Motorcycles.Remove(_context.Motorcycles.Single(m => m.MotorcycleId == motorcycle.MotorcycleId));

        // Act
        _context.SaveChanges();

        // Assert
        Assert.Empty(_context.Motorcycles.AsNoTracking().Where(m => m.MotorcycleId == motorcycle.MotorcycleId));
    }

    [Fact]
    public void DeleteVisit_StillDeletesItsImageRows()
    {
        // Arrange
        VisitModel visit = AddVisit(AddLocation(), AddMotorcycle("any"));
        _context.VisitImages.Add(new VisitImage { VisitId = visit.VisitId, FileName = "photo.jpg" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        _context.Visits.Remove(_context.Visits.Single(v => v.VisitId == visit.VisitId));

        // Act
        _context.SaveChanges();

        // Assert
        Assert.Empty(_context.VisitImages.AsNoTracking().Where(i => i.VisitId == visit.VisitId));
    }
}
