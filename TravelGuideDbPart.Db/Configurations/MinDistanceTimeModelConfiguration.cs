using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TravelGuideCore.Domain.MinDistanceTimeModels;

namespace TravelGuideDbPart.Db.Configurations;

public sealed class MinDistanceTimeModelConfiguration : IEntityTypeConfiguration<MinDistanceTimeModel>
{
    public void Configure(EntityTypeBuilder<MinDistanceTimeModel> builder)
    {
        const string tableName = "MinDistanceTimes";
        builder.ToTable(tableName);

        builder.HasKey(e => e.MinDistanceTimeId);

        //ერთი და იგივე დრო ცნობარში ორჯერ არ უნდა შეინახოს
        builder.HasIndex(e => e.MinDistanceTime).IsUnique();
    }
}
