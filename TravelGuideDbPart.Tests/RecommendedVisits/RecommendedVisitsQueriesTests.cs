using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore.Storage;
using TravelGuideCore.Application.RecommendedVisits;
using TravelGuideCore.Domain;
using TravelGuideCore.Domain.FromPointModels;
using TravelGuideCore.Domain.LocationModels;
using TravelGuideCore.Domain.MinDistanceTimeModels;
using TravelGuideCore.Domain.MotorcycleModels;
using TravelGuideCore.Domain.PlaceModels;
using TravelGuideCore.Domain.PlacesByLocations;
using TravelGuideCore.Domain.RouteDistanceModels;
using TravelGuideCore.Domain.VisitModels;
using TravelGuideDbPart.Db;
using TravelGuideDbPart.Tests.TestInfrastructure;
using Xunit;

namespace TravelGuideDbPart.Tests.RecommendedVisits;

// Every test runs in its own transaction on the fixture's SQL Server database and rolls it back in Dispose.
// The start point is (41.5, 44.5): there the longitude difference is shortened by cos(41.5°), cos² ≈ 0.5609,
// so one degree to the east weighs about as much as 0.749 degrees to the north.
public sealed class RecommendedVisitsQueriesTests : IClassFixture<SqlServerDatabaseFixture>, IDisposable
{
    private const double StartLatitude = 41.5;
    private const double StartLongitude = 44.5;
    private const int AnyVisitsCount = 100;

    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);
    private static readonly TimeSpan ThreeHours = TimeSpan.FromHours(3);

    private readonly TravelGuideDbContext _context;
    private readonly RecommendedVisitsQueries _sut;
    private readonly IDbContextTransaction _transaction;

    public RecommendedVisitsQueriesTests(SqlServerDatabaseFixture fixture)
    {
        _context = fixture.NewContext();
        _transaction = _context.Database.BeginTransaction();
        _sut = new RecommendedVisitsQueries(_context);
    }

    public void Dispose()
    {
        _transaction.Dispose();
        _context.Dispose();
    }

    private LocationModel AddLocation(double latitude, double longitude)
    {
        var location = new LocationModel { Latitude = latitude, Longitude = longitude };
        _context.Locations.Add(location);
        _context.SaveChanges();
        return location;
    }

    private LocationModel AddStart()
    {
        return AddLocation(StartLatitude, StartLongitude);
    }

    private PlaceModel AddPlace(string name, params LocationModel[] locations)
    {
        var place = new PlaceModel { Name = name };
        _context.Places.Add(place);
        _context.SaveChanges();
        foreach (LocationModel location in locations)
        {
            _context.PlacesByLocations.Add(new PlaceByLocation
            {
                PlaceId = place.PlaceId, LocationId = location.LocationId
            });
        }

        _context.SaveChanges();
        return place;
    }

    // the common case: a place with a single location
    private LocationModel AddPlaceLocation(double latitude, double longitude = StartLongitude)
    {
        LocationModel location = AddLocation(latitude, longitude);
        AddPlace($"Place {location.LocationId}", location);
        return location;
    }

    private void AddRoute(LocationModel start, LocationModel end, TimeSpan roadTime, double roadDistance = 10)
    {
        _context.RouteDistances.Add(new RouteDistanceModel
        {
            StartLocationId = start.LocationId,
            EndLocationId = end.LocationId,
            RoadTime = roadTime,
            RoadDistance = roadDistance,
            AirDistance = 1
        });
        _context.SaveChanges();
    }

    private void AddVisits(LocationModel location, int count)
    {
        MotorcycleModel? motorcycle = _context.Motorcycles.Local.FirstOrDefault();
        if (motorcycle is null)
        {
            motorcycle = new MotorcycleModel { MotorcycleKey = "test" };
            _context.Motorcycles.Add(motorcycle);
            _context.SaveChanges();
        }

        for (int i = 0; i < count; i++)
        {
            _context.Visits.Add(new VisitModel
            {
                LocationId = location.LocationId,
                MotorcycleId = motorcycle.MotorcycleId,
                VisitDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
            });
        }

        _context.SaveChanges();
    }

    private List<int> NearestLocationIds(LocationModel start, EOrderVisitsBy orderVisitsBy,
        TimeSpan? minRoadTime = null, TimeSpan? maxRoadTime = null, int maxVisitsCount = AnyVisitsCount,
        int skip = 0, int take = 100)
    {
        return
        [
            .. _sut.GetNearestPlaces(start, skip, take, minRoadTime ?? TimeSpan.Zero,
                maxRoadTime ?? TimeSpan.MaxValue, maxVisitsCount, orderVisitsBy).Select(s => s.LocationId)
        ];
    }

    private static int[] Ids(params LocationModel[] locations)
    {
        return [.. locations.Select(s => s.LocationId)];
    }

    [Fact]
    public void GetMinDistanceTimes_WhenTableIsEmpty_ReturnsEmptyList()
    {
        // Act
        List<TimeSpan> result = _sut.GetMinDistanceTimes();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void GetMinDistanceTimes_ReturnsTheTimesInAscendingOrder()
    {
        // Arrange
        _context.MinDistanceTimes.AddRange(new MinDistanceTimeModel { MinDistanceTime = ThreeHours },
            new MinDistanceTimeModel { MinDistanceTime = OneHour },
            new MinDistanceTimeModel { MinDistanceTime = TwoHours });
        _context.SaveChanges();
        TimeSpan[] expected = [OneHour, TwoHours, ThreeHours];

        // Act
        List<TimeSpan> result = _sut.GetMinDistanceTimes();

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetVisitCountsByLocationIds_CountsTheVisitsOfEveryRequestedLocation()
    {
        // Arrange
        LocationModel visitedTwice = AddLocation(41.6, 44.6);
        LocationModel visitedOnce = AddLocation(41.7, 44.7);
        LocationModel neverVisited = AddLocation(41.8, 44.8);
        LocationModel notRequested = AddLocation(41.9, 44.9);
        AddVisits(visitedTwice, 2);
        AddVisits(visitedOnce, 1);
        AddVisits(notRequested, 1);

        // Act
        Dictionary<int, int> result = _sut.GetVisitCountsByLocationIds(
            [visitedTwice.LocationId, visitedOnce.LocationId, neverVisited.LocationId]);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal(2, result[visitedTwice.LocationId]);
        Assert.Equal(1, result[visitedOnce.LocationId]);
    }

    [Fact]
    public void GetVisitCountsByLocationIds_WhenNoLocationIsRequested_ReturnsEmptyDictionary()
    {
        // Arrange
        AddVisits(AddLocation(41.6, 44.6), 1);

        // Act
        Dictionary<int, int> result = _sut.GetVisitCountsByLocationIds([]);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByRoadTime_PutsRoutedLocationsFirstInRoadTimeOrder()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel slowRoute = AddPlaceLocation(41.6);
        LocationModel fastRoute = AddPlaceLocation(42.0);
        LocationModel withoutRoute = AddPlaceLocation(41.55);
        AddRoute(start, slowRoute, TwoHours);
        AddRoute(start, fastRoute, OneHour);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime);

        // Assert
        Assert.Equal(Ids(fastRoute, slowRoute, withoutRoute), result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByRoadTime_BreaksEqualRoadTimesByAirDistance()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel farRouted = AddPlaceLocation(42.0);
        LocationModel nearRouted = AddPlaceLocation(41.6);
        LocationModel farWithoutRoute = AddPlaceLocation(43.0);
        LocationModel nearWithoutRoute = AddPlaceLocation(41.7);
        AddRoute(start, farRouted, OneHour);
        AddRoute(start, nearRouted, OneHour);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime);

        // Assert
        Assert.Equal(Ids(nearRouted, farRouted, nearWithoutRoute, farWithoutRoute), result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByRoadTime_LoadsThePlaceAndTheLocation()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel location = AddLocation(41.6, 44.6);
        AddPlace("Gergeti", location);

        // Act
        PlaceByLocation result = Assert.Single(_sut.GetNearestPlaces(start, 0, 10, TimeSpan.Zero,
            TimeSpan.MaxValue, AnyVisitsCount, EOrderVisitsBy.RoadTime));

        // Assert
        Assert.Equal("Gergeti", result.PlaceNavigation.Name);
        Assert.Equal(41.6, result.LocationNavigation.Latitude);
        Assert.Equal(44.6, result.LocationNavigation.Longitude);
    }

    [Fact]
    public void GetNearestPlaces_OrderByRoadDistance_PutsRoutedLocationsFirstInRoadDistanceOrder()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel longRoad = AddPlaceLocation(41.6);
        LocationModel shortRoad = AddPlaceLocation(42.0);
        LocationModel withoutRoute = AddPlaceLocation(41.55);
        AddRoute(start, longRoad, OneHour, 50);
        AddRoute(start, shortRoad, TwoHours, 20);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadDistance);

        // Assert
        Assert.Equal(Ids(shortRoad, longRoad, withoutRoute), result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByRoadDistance_BreaksEqualRoadDistancesByAirDistance()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel farRouted = AddPlaceLocation(42.0);
        LocationModel nearRouted = AddPlaceLocation(41.6);
        LocationModel farWithoutRoute = AddPlaceLocation(43.0);
        LocationModel nearWithoutRoute = AddPlaceLocation(41.7);
        AddRoute(start, farRouted, OneHour, 30);
        AddRoute(start, nearRouted, TwoHours, 30);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadDistance);

        // Assert
        Assert.Equal(Ids(nearRouted, farRouted, nearWithoutRoute, farWithoutRoute), result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByAirDistance_IgnoresTheRoutes()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel near = AddPlaceLocation(41.6);
        LocationModel far = AddPlaceLocation(42.0);
        LocationModel middle = AddPlaceLocation(41.8);
        AddRoute(start, near, ThreeHours, 300);
        AddRoute(start, far, OneHour, 10);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(Ids(near, middle, far), result);
    }

    [Fact]
    public void GetNearestPlaces_OrderByAirDistance_MeasuresLatitudeDifferencesInBothDirections()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel southFar = AddPlaceLocation(41.0);
        LocationModel northNear = AddPlaceLocation(41.8);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(Ids(northNear, southFar), result);
    }

    // 1° east weighs cos²(41.5°) ≈ 0.561 against 0.76² = 0.578 to the north: the east location is nearer
    [Fact]
    public void GetNearestPlaces_OrderByAirDistance_ShortensLongitudeDifferencesByTheLatitudeCosine()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel north = AddPlaceLocation(42.26);
        LocationModel east = AddPlaceLocation(StartLatitude, 45.5);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(Ids(east, north), result);
    }

    // 1° east weighs cos²(41.5°) ≈ 0.561 against 0.7² = 0.49 to the north: the north location is nearer
    [Fact]
    public void GetNearestPlaces_OrderByAirDistance_ShortensLongitudeDifferencesNoMoreThanTheCosine()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel east = AddPlaceLocation(StartLatitude, 45.5);
        LocationModel north = AddPlaceLocation(42.2);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(Ids(north, east), result);
    }

    [Fact]
    public void GetNearestPlaces_MinRoadTime_KeepsOnlyRoutesOfAtLeastTheMinimum()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel oneHour = AddPlaceLocation(41.6);
        LocationModel twoHours = AddPlaceLocation(41.7);
        LocationModel threeHours = AddPlaceLocation(41.8);
        AddPlaceLocation(41.55);
        AddRoute(start, oneHour, OneHour);
        AddRoute(start, twoHours, TwoHours);
        AddRoute(start, threeHours, ThreeHours);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime, TwoHours);

        // Assert
        Assert.Equal(Ids(twoHours, threeHours), result);
    }

    [Fact]
    public void GetNearestPlaces_MinRoadTime_IgnoresRoutesFromAnotherStart()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel otherStart = AddLocation(40.0, 40.0);
        LocationModel shortFromStart = AddPlaceLocation(41.6);
        LocationModel onlyFromOtherStart = AddPlaceLocation(41.7);
        AddRoute(start, shortFromStart, OneHour);
        AddRoute(otherStart, shortFromStart, ThreeHours);
        AddRoute(otherStart, onlyFromOtherStart, ThreeHours);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime, TwoHours);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void GetNearestPlaces_MaxRoadTime_KeepsOnlyRoutesOfAtMostTheMaximum()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel oneHour = AddPlaceLocation(41.6);
        LocationModel twoHours = AddPlaceLocation(41.7);
        LocationModel threeHours = AddPlaceLocation(41.8);
        AddPlaceLocation(41.55);
        AddRoute(start, oneHour, OneHour);
        AddRoute(start, twoHours, TwoHours);
        AddRoute(start, threeHours, ThreeHours);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime, maxRoadTime: TwoHours);

        // Assert
        Assert.Equal(Ids(oneHour, twoHours), result);
    }

    [Fact]
    public void GetNearestPlaces_MaxRoadTime_IgnoresRoutesFromAnotherStart()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel otherStart = AddLocation(40.0, 40.0);
        LocationModel onlyFromOtherStart = AddPlaceLocation(41.6);
        AddRoute(otherStart, onlyFromOtherStart, OneHour);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime, maxRoadTime: TwoHours);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void GetNearestPlaces_WithoutRoadTimeLimits_KeepsLocationsWithoutRoute()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel withoutRoute = AddPlaceLocation(41.6);
        LocationModel routed = AddPlaceLocation(41.7);
        AddRoute(start, routed, OneHour);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime);

        // Assert
        Assert.Equal(Ids(routed, withoutRoute), result);
    }

    [Fact]
    public void GetNearestPlaces_MaxVisitsCount_KeepsLocationsVisitedAtMostThatManyTimes()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel unvisited = AddPlaceLocation(41.6);
        LocationModel visitedOnce = AddPlaceLocation(41.7);
        LocationModel visitedTwice = AddPlaceLocation(41.8);
        AddVisits(visitedOnce, 1);
        AddVisits(visitedTwice, 2);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance, maxVisitsCount: 1);

        // Assert
        Assert.Equal(Ids(unvisited, visitedOnce), result);
    }

    [Fact]
    public void GetNearestPlaces_MaxVisitsCountZero_KeepsOnlyUnvisitedLocations()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel unvisited = AddPlaceLocation(41.6);
        LocationModel visited = AddPlaceLocation(41.7);
        AddVisits(visited, 1);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance, maxVisitsCount: 0);

        // Assert
        Assert.Equal(Ids(unvisited), result);
    }

    [Fact]
    public void GetNearestPlaces_SkipAndTake_ReturnTheRequestedPortion()
    {
        // Arrange
        LocationModel start = AddStart();
        AddPlaceLocation(41.6);
        LocationModel second = AddPlaceLocation(41.7);
        LocationModel third = AddPlaceLocation(41.8);
        AddPlaceLocation(41.9);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance, skip: 1, take: 2);

        // Assert
        Assert.Equal(Ids(second, third), result);
    }

    [Fact]
    public void GetNearestPlaces_EqualDistancesOfASharedLocation_AreOrderedByPlaceId()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel shared = AddLocation(41.6, StartLongitude);
        PlaceModel first = AddPlace("First", shared);
        PlaceModel second = AddPlace("Second", shared);
        int[] expected = [first.PlaceId, second.PlaceId];

        // Act
        List<PlaceByLocation> result = _sut.GetNearestPlaces(start, 0, 10, TimeSpan.Zero, TimeSpan.MaxValue,
            AnyVisitsCount, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(expected, result.Select(s => s.PlaceId));
    }

    // the east and the west location lie exactly 0.25° from the start: only the location id can order them
    [Fact]
    public void GetNearestPlaces_EqualDistancesOfOnePlace_AreOrderedByLocationId()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel east = AddLocation(StartLatitude, 44.75);
        LocationModel west = AddLocation(StartLatitude, 44.25);
        AddPlace("Two sides", west, east);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.AirDistance);

        // Assert
        Assert.Equal(Ids(east, west), result);
    }

    [Fact]
    public void GetNearestPlaces_RoutesFromAnotherStart_DoNotOrderTheList()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel otherStart = AddLocation(40.0, 40.0);
        LocationModel routedFromOtherStart = AddPlaceLocation(41.6);
        LocationModel routedFromStart = AddPlaceLocation(41.7);
        AddRoute(otherStart, routedFromOtherStart, TimeSpan.FromMinutes(10));
        AddRoute(start, routedFromStart, TwoHours);

        // Act
        List<int> result = NearestLocationIds(start, EOrderVisitsBy.RoadTime);

        // Assert
        Assert.Equal(Ids(routedFromStart, routedFromOtherStart), result);
    }

    [Fact]
    public void GetFromPointsWithLocation_ReturnsOnlyFromPointsWithALocationOrderedByName()
    {
        // Arrange
        AddFromPoint("Tbilisi", AddLocation(41.7, 44.8));
        AddFromPoint("Batumi", AddLocation(41.6, 41.6));
        AddFromPoint("Kutaisi", null);
        string[] expected = ["Batumi", "Tbilisi"];

        // Act
        List<FromPointModel> result = _sut.GetFromPointsWithLocation();

        // Assert
        Assert.Equal(expected, result.Select(s => s.Name));
    }

    [Fact]
    public void GetFromPointsWithLocation_LoadsTheLocations()
    {
        // Arrange
        AddFromPoint("Tbilisi", AddLocation(41.7, 44.8));

        // Act
        FromPointModel result = Assert.Single(_sut.GetFromPointsWithLocation());

        // Assert
        Assert.NotNull(result.LocationNavigation);
        Assert.Equal(41.7, result.LocationNavigation.Latitude);
        Assert.Equal(44.8, result.LocationNavigation.Longitude);
    }

    [Fact]
    public void GetFromPointLocation_ReturnsTheLocationOfTheFromPoint()
    {
        // Arrange
        LocationModel location = AddLocation(41.7, 44.8);
        FromPointModel fromPoint = AddFromPoint("Tbilisi", location);

        // Act
        LocationModel? result = _sut.GetFromPointLocation(fromPoint.FromPointId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(location.LocationId, result.LocationId);
        Assert.Equal(41.7, result.Latitude);
    }

    [Fact]
    public void GetFromPointLocation_WhenTheFromPointHasNoLocation_ReturnsNull()
    {
        // Arrange
        FromPointModel fromPoint = AddFromPoint("Kutaisi", null);

        // Act
        LocationModel? result = _sut.GetFromPointLocation(fromPoint.FromPointId);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void GetFromPointLocation_WhenTheFromPointDoesNotExist_ReturnsNull()
    {
        // Act
        LocationModel? result = _sut.GetFromPointLocation(-1);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void GetRouteDistances_ReturnsOnlyTheRoutesFromTheStartToTheRequestedLocations()
    {
        // Arrange
        LocationModel start = AddStart();
        LocationModel otherStart = AddLocation(40.0, 40.0);
        LocationModel routed = AddLocation(41.6, 44.6);
        LocationModel notRequested = AddLocation(41.7, 44.7);
        LocationModel onlyFromOtherStart = AddLocation(41.8, 44.8);
        LocationModel withoutRoute = AddLocation(41.9, 44.9);
        AddRoute(start, routed, TwoHours, 120);
        AddRoute(start, notRequested, OneHour);
        AddRoute(otherStart, onlyFromOtherStart, OneHour);

        // Act
        Dictionary<int, RouteDistanceModel> result = _sut.GetRouteDistances(start.LocationId,
            [routed.LocationId, onlyFromOtherStart.LocationId, withoutRoute.LocationId]);

        // Assert
        KeyValuePair<int, RouteDistanceModel> route = Assert.Single(result);
        Assert.Equal(routed.LocationId, route.Key);
        Assert.Equal(TwoHours, route.Value.RoadTime);
        Assert.Equal(120, route.Value.RoadDistance);
    }

    [Fact]
    public void GetRouteDistances_WhenNoLocationIsRequested_ReturnsEmptyDictionary()
    {
        // Arrange
        LocationModel start = AddStart();
        AddRoute(start, AddLocation(41.6, 44.6), OneHour);

        // Act
        Dictionary<int, RouteDistanceModel> result = _sut.GetRouteDistances(start.LocationId, []);

        // Assert
        Assert.Empty(result);
    }

    private FromPointModel AddFromPoint(string name, LocationModel? location)
    {
        var fromPoint = new FromPointModel { Name = name, LocationId = location?.LocationId };
        _context.FromPoints.Add(fromPoint);
        _context.SaveChanges();
        return fromPoint;
    }
}
