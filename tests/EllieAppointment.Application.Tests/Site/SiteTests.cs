using EllieAppointment.Application.Site;
using EllieAppointment.Application.Tests.Appointments;
using EllieAppointment.Application.Tests.Availability;
using EllieAppointment.Application.Tests.Email;
using EllieAppointment.Application.Tests.Posts;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Posts;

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
    private readonly FakePostStore _posts;
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    public SiteTests() => _posts = new FakePostStore(_setup.ClientId);

    [Fact]
    public async Task The_site_lists_active_branches_with_their_bookable_services_and_staff()
    {
        _setup.Haircut.SetPrice(350m);
        var davao = _setup.Catalog.AddBranch("Davao");
        new ClientBranches(_setup.ClientId, 5, _setup.Catalog.Branches).Deactivate(davao.Id).Succeeded.Should().BeTrue();

        var site = (await Directory(new FakeThemeStore(ClientTheme.Default(_setup.ClientId))).LoadAsync(_cancellationToken))!;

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
    public async Task The_site_takes_the_client_s_design_colors_text_and_pictures()
    {
        var theme = new ClientTheme(SiteDesign.Bold, new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero));
        theme.AssignToClient(_setup.ClientId);
        theme.SetTexts(new ThemeTexts("Look sharp", null, null, null));
        theme.SetImage(BrandingImage.Logo, "logo-key");

        var site = (await Directory(new FakeThemeStore(theme)).LoadAsync(_cancellationToken))!;

        site.Look.Design.Should().Be(SiteDesign.Bold);
        site.Look.Palette.Primary.Should().Be(ThemeColors.DefaultsFor(SiteDesign.Bold).Primary);
        site.Look.Texts.HeroHeading.Should().Be("Look sharp");
        site.Look.Has(BrandingImage.Logo).Should().BeTrue();
        site.Look.Has(BrandingImage.Hero).Should().BeFalse();
        site.Look.Version.Should().Be(theme.UpdatedUtc.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task The_site_shows_the_newest_published_posts_only_while_the_module_is_on()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        for (var count = 1; count <= 4; count++)
        {
            var post = new Post($"News {count}", $"news-{count}", null, now);
            post.Publish(now.AddDays(count));
            _posts.Posts.Add(post);
        }

        _posts.Posts.Add(new Post("Draft", "draft", null, now));

        var site = (await Directory(new FakeThemeStore(ClientTheme.Default(_setup.ClientId))).LoadAsync(_cancellationToken))!;
        site.LatestPosts.Select(post => post.Title).Should().Equal("News 4", "News 3", "News 2");
        site.HasPosts.Should().BeTrue();

        _posts.Module = new Application.Posts.PostModule(false, null);
        (await Directory(new FakeThemeStore(ClientTheme.Default(_setup.ClientId))).LoadAsync(_cancellationToken))!.HasPosts.Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_current_client_there_is_no_site() =>
        (await Directory(new FakeThemeStore(null)).LoadAsync(_cancellationToken)).Should().BeNull();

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

    [Fact]
    public async Task The_listing_gives_each_active_branch_its_address_contact_and_opening_hours()
    {
        _setup.Makati.SetAddress("1 Ayala Ave", "Makati", "Metro Manila", "1226");
        _setup.Makati.SetContact("02 8123 4567", "makati@example.com");
        (await _setup.Schedule.UpdateAsync(schedule => schedule.SetOpeningHours(_setup.Makati.Id, WeeklyHours.From(ScheduleTestSetup.Weekdays(9, 18)), ScheduleTestSetup.Now), _cancellationToken))
            .Succeeded.Should().BeTrue();
        new ClientBranches(_setup.ClientId, 5, _setup.Catalog.Branches).Deactivate(_setup.Cebu.Id).Succeeded.Should().BeTrue();

        var branches = await new SiteListing(_setup.Schedule).LoadAsync(_cancellationToken);

        var makati = branches.Should().ContainSingle().Which;
        makati.Should().BeEquivalentTo(new { Name = "Makati", StreetAddress = "1 Ayala Ave", City = "Makati", Province = "Metro Manila", PostalCode = "1226", Phone = "02 8123 4567", Email = "makati@example.com" });
        makati.OpeningHours.Select(range => (range.Day, range.Time.StartMinute, range.Time.EndMinute)).Should().Equal(
            ScheduleTestSetup.Weekdays(9, 18).Select(range => (range.Day, range.Time.StartMinute, range.Time.EndMinute)));
    }

    [Fact]
    public async Task The_description_is_the_start_of_the_hero_text_or_a_plain_line()
    {
        var theme = ClientTheme.Default(_setup.ClientId);
        var site = (await Directory(new FakeThemeStore(theme)).LoadAsync(_cancellationToken))!;
        site.Description.Should().Be("Make an appointment with Bella Salon online.");
        (site with { Branches = [] }).Description.Should().Be("Bella Salon");

        theme.SetTexts(new ThemeTexts(null, string.Join(' ', Enumerable.Repeat("Unhurried cuts and color.", 10)), null, null));
        var described = (await Directory(new FakeThemeStore(theme)).LoadAsync(_cancellationToken))!.Description;

        described.Should().StartWith("Unhurried cuts and color. Unhurried").And.EndWith("…");
        described.Length.Should().BeLessThanOrEqualTo(SitePosts.ExcerptLength);
    }

    private ContactHandler Handler() => new(_setup.Catalog, _setup.Appointments, _recipients, _emails, _setup.Clock);

    private static ContactMessage Message(Guid? branchId) =>
        new(branchId, "Ana Reyes", "ana@example.com", null, "Do you do <i>perms</i>?", AcceptedPrivacyNotice: true, Honeypot: null);

    private SiteDirectory Directory(FakeThemeStore themes) => new(_setup.Catalog, themes, new SitePosts(_posts, new FakeFileStorage()));
}
