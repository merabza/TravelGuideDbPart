using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TravelGuideCore.Domain.LocationModels;
using TravelGuideCore.Domain.MotorcycleModels;
using TravelGuideCore.Domain.VisitModels;

namespace TravelGuideDbPart.Db.Configurations;

public sealed class VisitModelConfiguration : IEntityTypeConfiguration<VisitModel>
{
    public const int CommentLength = 1000;

    public void Configure(EntityTypeBuilder<VisitModel> builder)
    {
        const string tableName = "Visits";
        builder.ToTable(tableName);

        builder.HasKey(e => e.VisitId);

        builder.Property(e => e.Comment).HasMaxLength(CommentLength);

        //ნავიგაციები საჭირო არ არის — ჩანაწერები პირდაპირ იდენტიფიკატორებით იქმნება.
        //ვიზიტი ლოკაციას ებმება და არა ადგილს (Locations საზიარო ჩანაწერებია — PlacesByLocations)
        //ვიზიტები ხელით შეყვანილი მონაცემებია, ამიტომ ლოკაციის ან მოტოციკლის წაშლას კასკადით არ მიჰყვებიან:
        //ბაზა ვიზიტების მქონე ლოკაციის ან მოტოციკლის წაშლაზე უარს ამბობს (Restrict, SQL Server-ში NO ACTION)
        builder.HasOne<LocationModel>().WithMany().HasForeignKey(e => e.LocationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MotorcycleModel>().WithMany().HasForeignKey(e => e.MotorcycleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
