using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class ClientThemeConfiguration : IEntityTypeConfiguration<ClientTheme>
{
    private const int ColorLength = 7;
    private const int StorageKeyLength = 200;

    private static readonly ValueConverter<HexColor, string> _colorConverter = new(color => color.ToString(), text => HexColor.Parse(text));

    public void Configure(EntityTypeBuilder<ClientTheme> builder)
    {
        builder.ToTable("client_themes", table =>
        {
            table.HasCheckConstraint("ck_client_themes_design", "design IN ('Fresh', 'Bold', 'Elegant')");
            table.HasCheckConstraint(
                "ck_client_themes_colors",
                "primary_color ~ '^#[0-9a-f]{6}$' AND background_color ~ '^#[0-9a-f]{6}$' AND text_color ~ '^#[0-9a-f]{6}$'");
        });

        builder.Property(theme => theme.Id).ValueGeneratedNever();
        builder.Property(theme => theme.Design).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Ignore(theme => theme.Colors);
        builder.Property(theme => theme.PrimaryColor).HasConversion(_colorConverter).HasMaxLength(ColorLength).IsFixedLength();
        builder.Property(theme => theme.BackgroundColor).HasConversion(_colorConverter).HasMaxLength(ColorLength).IsFixedLength();
        builder.Property(theme => theme.TextColor).HasConversion(_colorConverter).HasMaxLength(ColorLength).IsFixedLength();
        builder.Property(theme => theme.HeroHeading).HasMaxLength(ThemeTexts.MaxHeadingLength);
        builder.Property(theme => theme.HeroText).HasMaxLength(ThemeTexts.MaxHeroTextLength);
        builder.Property(theme => theme.AboutHeading).HasMaxLength(ThemeTexts.MaxHeadingLength);
        builder.Property(theme => theme.AboutText).HasMaxLength(ThemeTexts.MaxAboutTextLength);
        builder.Property(theme => theme.ContactPhone).HasMaxLength(ThemeContact.MaxPhoneLength);
        builder.Property(theme => theme.ContactEmail).HasMaxLength(ThemeContact.MaxEmailLength);
        builder.Property(theme => theme.FacebookUrl).HasMaxLength(ThemeContact.MaxUrlLength);
        builder.Property(theme => theme.InstagramUrl).HasMaxLength(ThemeContact.MaxUrlLength);
        builder.Property(theme => theme.LogoKey).HasMaxLength(StorageKeyLength);
        builder.Property(theme => theme.HeroImageKey).HasMaxLength(StorageKeyLength);
        builder.Property(theme => theme.AboutImageKey).HasMaxLength(StorageKeyLength);

        builder.HasOne<Client>().WithOne().HasForeignKey<ClientTheme>(theme => theme.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(theme => theme.ClientId).IsUnique();
    }
}
