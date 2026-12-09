using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Posts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("posts", table => table.HasCheckConstraint("ck_posts_status", "status IN ('Draft', 'Published')"));
        builder.Property(post => post.Id).ValueGeneratedNever();
        builder.Property(post => post.Title).HasMaxLength(Post.MaxTitleLength);
        builder.Property(post => post.Slug).HasMaxLength(SchemaLimits.SlugLength);
        builder.Property(post => post.Body).HasMaxLength(Post.MaxBodyLength);
        builder.Property(post => post.Status).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);

        // A save based on an older copy of the post is refused instead of overwriting a newer change.
        builder.Property(post => post.UpdatedUtc).IsConcurrencyToken();

        builder.Ignore(post => post.Cover);
        builder.Ignore(post => post.IsPublished);
        builder.Ignore(post => post.CanChangeSlug);
        builder.Ignore(post => post.ImageBytes);

        builder.HasOne<Client>().WithMany().HasForeignKey(post => post.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(post => new { post.ClientId, post.Id });
        builder.HasIndex(post => new { post.ClientId, post.Slug }).IsUnique();
        builder.HasIndex(post => new { post.ClientId, post.Status, post.PublishedUtc });

        // The pictures carry the client too, so a picture can never belong to another client's post.
        builder.HasMany(post => post.Images).WithOne()
            .HasForeignKey(image => new { image.ClientId, image.PostId })
            .HasPrincipalKey(post => new { post.ClientId, post.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(post => post.Images).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
