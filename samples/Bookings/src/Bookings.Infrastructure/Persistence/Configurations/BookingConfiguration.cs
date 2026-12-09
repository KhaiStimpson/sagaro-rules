using Bookings.Domain.Bookings;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookings.Infrastructure.Persistence.Configurations;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasConversion(id => id.Value, value => new BookingId(value));
        builder.Property(b => b.CustomerId).HasConversion(id => id.Value, value => new CustomerId(value));
        builder.Property(b => b.SlotId).HasConversion(id => id.Value, value => new SlotId(value));
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(b => b.PaymentReference).HasMaxLength(64);
        builder.OwnsOne(b => b.Total, money =>
        {
            money.Property(m => m.Amount).HasColumnName("total_amount").HasPrecision(12, 2);
            money.Property(m => m.Currency).HasColumnName("total_currency").HasMaxLength(3);
        });
        builder.Property<DateTime>(BookingsDbContext.UpdatedUtc);
        builder.HasIndex(b => new { b.SlotId, b.Status });
    }
}
