using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Site;

/// <param name="BranchId">The branch the visitor picked; may be null when the client has one active branch.</param>
/// <param name="Name">Their name.</param>
/// <param name="Email">Where the business replies.</param>
/// <param name="Mobile">Optional.</param>
/// <param name="Message">What they want to ask.</param>
/// <param name="AcceptedPrivacyNotice">Whether they ticked the privacy notice.</param>
/// <param name="Honeypot">A hidden field that must stay empty.</param>
public sealed record ContactMessage(Guid? BranchId, string? Name, string? Email, string? Mobile, string? Message, bool AcceptedPrivacyNotice, string? Honeypot);

/// <summary>
/// The home page's contact form: the message is kept as an inquiry of the chosen branch (for the follow-up list) and
/// emailed to that branch's managers, or the owner when it has none, with the visitor as reply-to.
/// </summary>
public sealed class ContactHandler(
    ICatalogStore catalogStore,
    IAppointmentStore store,
    IAlertRecipients alertRecipients,
    IEmailOutbox outbox,
    TimeProvider timeProvider)
{
    public async Task<Result> SendAsync(ContactMessage message, CancellationToken cancellationToken)
    {
        // Looks sent, so a bot learns nothing; nothing is kept or emailed.
        if (ContactInput.IsSpam(message.Honeypot))
        {
            return Result.Success;
        }

        if (ContactInput.Problem(message.Name, message.Email, message.Mobile, mobileRequired: false, message.AcceptedPrivacyNotice, out var email) is { } problem)
        {
            return Result.Failure(problem);
        }

        if (!Inquiry.IsValidMessage(message.Message))
        {
            return Result.Failure($"Enter your message, up to {Inquiry.MaxMessageLength} characters.");
        }

        if (await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure(ContactInput.SpamRefused);
        }

        var active = loaded.Catalog.Branches.Where(branch => branch.IsActive).ToList();
        var branch = message.BranchId is { } branchId ? active.SingleOrDefault(candidate => candidate.Id == branchId)
            : active.Count == 1 ? active[0]
            : null;
        if (branch is null)
        {
            return Result.Failure("Choose the branch your message is for.");
        }

        var inquiry = Inquiry.ForMessage(branch.Id, message.Name!, email, message.Mobile, message.Message!, timeProvider.GetUtcNow());
        await store.AddInquiryAsync(inquiry, cancellationToken);

        var content = new EmailContent()
            .Paragraph($"{inquiry.Name} sent a message through the website{(active.Count > 1 ? $" for {branch.Name}" : "")}:")
            .Paragraph(inquiry.Message!)
            .Paragraph(string.Join("\n", new[] { $"Email: {inquiry.Email}", inquiry.Mobile is { } mobile ? $"Mobile: {mobile}" : null }.OfType<string>()))
            .Paragraph("Reply to this email to answer them.");
        foreach (var recipient in await alertRecipients.ForBranchAsync(branch.Id, cancellationToken))
        {
            await outbox.QueueAsync(content.ToMessage(recipient, $"New message from {inquiry.Name}", inquiry.Email), EmailKind.ContactMessage, cancellationToken);
        }

        return Result.Success;
    }
}
