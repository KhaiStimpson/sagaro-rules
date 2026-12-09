using Bookings.Domain.Customers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookings.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasConversion(id => id.Value, value => new CustomerId(value));
        builder.Property(c => c.Name).HasMaxLength(200);
        builder.Property(c => c.Email)
            .HasConversion(email => email.Value, value => EmailAddress.Create(value).Value)
            .HasMaxLength(320);
        builder.Property(c => c.Phone).HasMaxLength(32);
        builder.Property<DateTime>(BookingsDbContext.UpdatedUtc);
        builder.HasIndex(c => c.Email).IsUnique();
    }
}
