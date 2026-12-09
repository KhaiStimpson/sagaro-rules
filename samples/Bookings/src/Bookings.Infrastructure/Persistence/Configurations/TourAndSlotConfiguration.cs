using Bookings.Domain.Tours;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookings.Infrastructure.Persistence.Configurations;

internal sealed class TourConfiguration : IEntityTypeConfiguration<Tour>
{
    public void Configure(EntityTypeBuilder<Tour> builder)
    {
        builder.ToTable("tours");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasConversion(id => id.Value, value => new TourId(value));
        builder.Property(t => t.Name).HasMaxLength(200);
        builder.OwnsOne(t => t.PricePerPerson, money =>
        {
            money.Property(m => m.Amount).HasColumnName("price_amount").HasPrecision(12, 2);
            money.Property(m => m.Currency).HasColumnName("price_currency").HasMaxLength(3);
        });
    }
}

internal sealed class SlotConfiguration : IEntityTypeConfiguration<Slot>
{
    public void Configure(EntityTypeBuilder<Slot> builder)
    {
        builder.ToTable("slots");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasConversion(id => id.Value, value => new SlotId(value));
        builder.Property(s => s.TourId).HasConversion(id => id.Value, value => new TourId(value));
        builder.Property(s => s.SeatsTaken).IsConcurrencyToken();
        builder.Ignore(s => s.SeatsLeft);
        builder.HasIndex(s => new { s.TourId, s.StartsAt });
    }
}
