using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> builder)
    {
        builder.Property(client => client.Id).ValueGeneratedNever();
        builder.Property(client => client.Name).HasMaxLength(Client.MaxNameLength);
        builder.Property(client => client.Slug).HasMaxLength(SchemaLimits.SlugLength);
        builder.Property(client => client.TimeZone).HasMaxLength(SchemaLimits.TimeZoneLength);
        builder.Property(client => client.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(client => client.Status).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(client => client.BranchLimit).HasDefaultValue(1);

        builder.HasIndex(client => client.Slug).IsUnique();
    }
}
