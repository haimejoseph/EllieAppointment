using EllieAppointment.Domain.Posts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class PostImageConfiguration : IEntityTypeConfiguration<PostImage>
{
    private const int StorageKeyLength = 200;

    public void Configure(EntityTypeBuilder<PostImage> builder)
    {
        builder.ToTable("post_images", table => table.HasCheckConstraint("ck_post_images_size_bytes", "size_bytes > 0"));
        builder.Property(image => image.Id).ValueGeneratedNever();
        builder.Property(image => image.FileKey).HasMaxLength(StorageKeyLength);
        builder.Property(image => image.ThumbnailKey).HasMaxLength(StorageKeyLength);
        builder.Property(image => image.AltText).HasMaxLength(PostImage.MaxAltTextLength);
    }
}
