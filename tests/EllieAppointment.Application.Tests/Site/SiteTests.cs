using EllieAppointment.Application.Site;
using EllieAppointment.Application.Tests.Appointments;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Application.Tests.Email;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Application.Tests.Site;

/// <summary>
/// The home page's data and contact form, over the schedule test client: Makati (Ana cuts hair, Cara does color) and
/// Cebu (Ben cuts hair).
/// </summary>
public sealed class SiteTests
{
    private readonly ScheduleTestSetup _setup = new();
    private readonly FakeAlertRecipients _recipients = new();
    private readonly RecordingOutbox _emails = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_site_lists_active_branches_with_their_bookable_services_and_staff()
    {
        _setup.Haircut.SetPrice(350m);
        var davao = _setup.Catalog.AddBranch("Davao");
        new ClientBranches(_setup.ClientId, 5, _setup.Catalog.Branches).Deactivate(davao.Id).Succeeded.Should().BeTrue();

        var site = (await new SiteDirectory(_setup.Catalog).LoadAsync(_cancellationToken))!;

        site.BusinessName.Should().Be("Bella Salon");
        site.Branches.Select(branch => branch.Name).Should().Equal("Cebu", "Makati");
        var makati = site.FindBranch("makati")!;
        makati.Services.Select(service => service.Name).Should().Equal("Hair color", "Haircut");
        var haircut = makati.FindService(_setup.Haircut.Id)!;
        haircut.Price.Should().Be("PHP 350");
        haircut.Duration.Should().Be("1 hr");
        haircut.Staff.Select(member => member.Name).Should().Equal("Ana");
        site.FindBranch("cebu")!.Services.Single().Staff.Select(member => member.Name).Should().Equal("Ben");
        site.Services.Select(service => service.Name).Should().Equal("Hair color", "Haircut");
        site.Services.Should().OnlyContain(service => service.Staff.Count == 0);
    }

    [Fact]
    public async Task A_message_is_kept_for_its_branch_and_emailed_to_its_recipients()
    {
        _recipients.Managers[_setup.Cebu.Id] = ["ben.manager@bella.example"];

        var sent = await Handler().SendAsync(Message(_setup.Cebu.Id), _cancellationToken);

        sent.Succeeded.Should().BeTrue(sent.Error);
        var inquiry = _setup.Appointments.Inquiries.Should().ContainSingle().Subject;
        inquiry.Kind.Should().Be(InquiryKind.ContactMessage);
        inquiry.BranchId.Should().Be(_setup.Cebu.Id);
        inquiry.Message.Should().Be("Do you do <i>perms</i>?");
        var email = _emails.Sent.Should().ContainSingle().Subject;
        email.To.Should().Be("ben.manager@bella.example");
        email.ReplyTo.Should().Be("ana@example.com");
        email.Subject.Should().Be("New message from Ana Reyes");
        email.TextBody.Should().Contain("for Cebu").And.Contain("Do you do <i>perms</i>?");
        email.HtmlBody.Should().NotContain("<i>perms</i>");
    }

    [Fact]
    public async Task With_several_branches_the_visitor_must_choose_one_of_them()
    {
        (await Handler().SendAsync(Message(null), _cancellationToken)).Error.Should().Contain("Choose the branch");
        (await Handler().SendAsync(Message(Guid.NewGuid()), _cancellationToken)).Error.Should().Contain("Choose the branch");
        _setup.Appointments.Inquiries.Should().BeEmpty();
    }

    [Fact]
    public async Task With_one_branch_no_choice_is_needed()
    {
        new ClientBranches(_setup.ClientId, 5, _setup.Catalog.Branches).Deactivate(_setup.Cebu.Id).Succeeded.Should().BeTrue();

        (await Handler().SendAsync(Message(null), _cancellationToken)).Succeeded.Should().BeTrue();

        _setup.Appointments.Inquiries.Single().BranchId.Should().Be(_setup.Makati.Id);
        _emails.Sent.Single().To.Should().Be(FakeAlertRecipients.Owner);
    }

    [Theory]
    [InlineData("", "ana@example.com", "", "Hello", true, "Enter your name")]
    [InlineData("Ana", "ana@", "", "Hello", true, "valid email")]
    [InlineData("Ana", "ana@example.com", "12", "Hello", true, "valid mobile")]
    [InlineData("Ana", "ana@example.com", "", " ", true, "Enter your message")]
    [InlineData("Ana", "ana@example.com", "", "Hello", false, "privacy notice")]
    public async Task A_message_is_checked_on_the_server(string name, string email, string mobile, string text, bool accepted, string problem)
    {
        var message = Message(_setup.Makati.Id) with { Name = name, Email = email, Mobile = mobile, Message = text, AcceptedPrivacyNotice = accepted };

        (await Handler().SendAsync(message, _cancellationToken)).Error.Should().Contain(problem);
        _setup.Appointments.Inquiries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_filled_honeypot_looks_sent_but_nothing_is_kept_or_emailed()
    {
        var sent = await Handler().SendAsync(Message(_setup.Makati.Id) with { Honeypot = "buy now" }, _cancellationToken);

        sent.Succeeded.Should().BeTrue();
        _setup.Appointments.Inquiries.Should().BeEmpty();
        _emails.Sent.Should().BeEmpty();
    }

    private ContactHandler Handler() => new(_setup.Catalog, _setup.Appointments, _recipients, _emails, _setup.Clock);

    private static ContactMessage Message(Guid? branchId) =>
        new(branchId, "Ana Reyes", "ana@example.com", null, "Do you do <i>perms</i>?", AcceptedPrivacyNotice: true, Honeypot: null);
}
