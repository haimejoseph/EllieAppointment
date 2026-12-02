using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EllieAppointment.Infrastructure.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.Property(payment => payment.Amount).HasPrecision(12, 2);
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(payment => payment.Method).HasConversion<string>().HasMaxLength(SchemaLimits.EnumLength);
        builder.Property(payment => payment.ReferenceNumber).HasMaxLength(Payment.MaxReferenceLength);
        builder.Property(payment => payment.Notes).HasMaxLength(Payment.MaxNotesLength);
        builder.Property(payment => payment.VoidReason).HasMaxLength(Payment.MaxVoidReasonLength);
        builder.Property(payment => payment.ReceiptKey).HasMaxLength(200);
        builder.Property(payment => payment.ReceiptContentType).HasMaxLength(50);
        builder.Property(payment => payment.ReceiptFileName).HasMaxLength(100);
        builder.Ignore(payment => payment.IsVoided);

        builder.HasOne<Client>().WithMany().HasForeignKey(payment => payment.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(payment => new { payment.ClientId, payment.PaidOn });
    }
}
