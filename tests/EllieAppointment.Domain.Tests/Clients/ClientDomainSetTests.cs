using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Tests.Clients;

public sealed class ClientDomainSetTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);
    private static readonly Guid _clientId = Guid.CreateVersion7();

    [Fact]
    public void An_added_hostname_is_normalized_unverified_and_not_primary()
    {
        var set = SetWithDefault(out _);

        var added = set.Add(" Book.BellaSalon.com. ", _now);

        added.Succeeded.Should().BeTrue();
        added.Value!.Hostname.Should().Be("book.bellasalon.com");
        added.Value.IsVerified.Should().BeFalse();
        added.Value.IsPrimary.Should().BeFalse();
        added.Value.ClientId.Should().Be(_clientId);
        set.Added.Should().ContainSingle();
    }

    [Fact]
    public void The_same_hostname_cannot_be_added_twice()
    {
        var set = SetWithDefault(out var defaultDomain);

        set.Add(defaultDomain.Hostname.ToUpperInvariant(), _now).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void An_invalid_hostname_is_refused()
    {
        var set = SetWithDefault(out _);

        set.Add("not a host/name", _now).Error.Should().Contain("not a valid hostname");
    }

    [Fact]
    public void Only_a_verified_hostname_can_become_the_main_address()
    {
        var set = SetWithDefault(out _);
        var added = set.Add("bellasalon.com", _now).Value!;

        set.MakePrimary(added.Id).Error.Should().Contain("Verify bellasalon.com");

        set.Verify(added.Id).Succeeded.Should().BeTrue();
        set.MakePrimary(added.Id).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void There_is_only_ever_one_main_address()
    {
        var set = SetWithDefault(out var defaultDomain);
        var added = set.Add("bellasalon.com", _now).Value!;
        set.Verify(added.Id);

        set.MakePrimary(added.Id);

        added.IsPrimary.Should().BeTrue();
        defaultDomain.IsPrimary.Should().BeFalse();
        set.Domains.Count(domain => domain.IsPrimary).Should().Be(1);
    }

    [Fact]
    public void The_main_address_cannot_be_removed()
    {
        var set = SetWithDefault(out var defaultDomain);

        set.Remove(defaultDomain.Id).Error.Should().Contain("main address");
        set.Domains.Should().Contain(defaultDomain);
    }

    [Fact]
    public void Removing_a_saved_hostname_marks_it_for_deletion()
    {
        var set = SetWithDefault(out _);
        var saved = new ClientDomain("bellasalon.com", _now, isPrimary: false, isVerified: true);
        saved.AssignToClient(_clientId);
        var withSaved = new ClientDomainSet(_clientId, [.. set.Domains, saved]);

        withSaved.Remove(saved.Id).Succeeded.Should().BeTrue();

        withSaved.Removed.Should().Equal(saved);
    }

    [Fact]
    public void Removing_a_hostname_added_in_the_same_change_just_drops_it()
    {
        var set = SetWithDefault(out _);
        var added = set.Add("bellasalon.com", _now).Value!;

        set.Remove(added.Id);

        set.Added.Should().BeEmpty();
        set.Removed.Should().BeEmpty();
    }

    [Fact]
    public void An_unknown_hostname_id_is_a_normal_failure()
    {
        var set = SetWithDefault(out _);

        set.Verify(Guid.NewGuid()).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Another_clients_hostname_cannot_join_the_set()
    {
        var foreign = new ClientDomain("other.example.com", _now, isPrimary: false, isVerified: true);
        foreign.AssignToClient(Guid.CreateVersion7());

        var act = () => new ClientDomainSet(_clientId, [foreign]);

        act.Should().Throw<ArgumentException>();
    }

    private static ClientDomainSet SetWithDefault(out ClientDomain defaultDomain)
    {
        defaultDomain = new ClientDomain("bella.yourapp.com", _now, isPrimary: true, isVerified: true);
        defaultDomain.AssignToClient(_clientId);
        return new ClientDomainSet(_clientId, [defaultDomain]);
    }
}
