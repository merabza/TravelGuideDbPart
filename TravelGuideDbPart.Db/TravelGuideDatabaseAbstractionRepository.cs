using BackendCarcass.Database;

namespace TravelGuideDbPart.Db;

//კარკასის ცხრილების სახელები და უფლებები TravelGuide-ის კონტექსტის მოდელიდან
public sealed class TravelGuideDatabaseAbstractionRepository : CarcassDatabaseAbstractionRepository
{
    // ReSharper disable once ConvertToPrimaryConstructor
    public TravelGuideDatabaseAbstractionRepository(TravelGuideDbContext dbContext) : base(dbContext)
    {
    }
}
