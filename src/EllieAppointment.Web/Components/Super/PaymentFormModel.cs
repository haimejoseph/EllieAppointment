using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain.Payments;

namespace EllieAppointment.Web.Components.Super;

public sealed record PaymentFormModel(
    decimal Amount,
    string Currency,
    int MonthsCovered,
    PaymentMethod Method,
    string? ReferenceNumber,
    DateOnly PaidOn,
    string? Notes)
{
    public static PaymentFormModel New(string currency, DateOnly today) =>
        new(0m, currency, 1, PaymentMethod.BankTransfer, null, today, null);

    public static PaymentFormModel From(PaymentInfo payment) =>
        new(payment.Amount, payment.Currency, payment.MonthsCovered, payment.Method, payment.ReferenceNumber, payment.PaidOn, payment.Notes);

    public PaymentInput ToInput() => new(Amount, Currency, MonthsCovered, Method, ReferenceNumber, PaidOn, Notes);
}
