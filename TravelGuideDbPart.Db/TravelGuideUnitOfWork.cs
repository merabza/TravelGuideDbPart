using BackendCarcass.Database;

namespace TravelGuideDbPart.Db;

//კარკასის სერვისების შენახვა და ტრანზაქციები TravelGuide-ის კონტექსტზე
public sealed class TravelGuideUnitOfWork : CarcassUnitOfWork
{
    // ReSharper disable once ConvertToPrimaryConstructor
    public TravelGuideUnitOfWork(TravelGuideDbContext dbContext) : base(dbContext)
    {
    }
}
