using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Posts;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class ClientDetail
{
    [Inject]
    private IClientAdministrationStore Store { get; set; } = default!;

    [Inject]
    private IAdminAccounts Accounts { get; set; } = default!;

    [Inject]
    private ClientSettingsHandler Settings { get; set; } = default!;

    [Inject]
    private ClientDomainsHandler Domains { get; set; } = default!;

    [Inject]
    private ClientAccountsHandler AccountsHandler { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private IAuditLog Audit { get; set; } = default!;

    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private PostSettings PostSettings { get; set; } = default!;

    private ClientDetails? _client;
    private IReadOnlyList<AdminAccountInfo> _accounts = [];
    private IReadOnlyList<AuditEntryInfo> _activity = [];
    private bool _notFound;
    private DateOnly _today;
    private DateTimeOffset _now;
    private bool _busy;

    private string _name = "";
    private string? _timeZone;
    private string _currency = "";
    private int _branchLimit;
    private int _graceDays;
    private int? _staffLimit;
    private bool _postsEnabled;
    private int? _postStorageMegabytes;
    private string? _newHostname;
    private string? _ownerName;
    private string? _ownerEmail;

    [Parameter]
    public Guid ClientId { get; set; }

    protected override Task OnParametersSetAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _client = await Store.GetAsync(ClientId, CancellationToken.None);
        _notFound = _client is null;
        if (_client is null)
        {
            return;
        }

        _accounts = await Accounts.ListForClientAsync(ClientId, CancellationToken.None);
        _activity = await Audit.ListAsync(ClientId, 20, CancellationToken.None);
        _now = TimeProvider.GetUtcNow();
        _today = Client.LocalDate(_client.TimeZone, _now);
        _name = _client.Name;
        _timeZone = _client.TimeZone;
        _currency = _client.Currency;
        _branchLimit = _client.BranchLimit;
        _graceDays = _client.GraceDays;
        _staffLimit = _client.StaffLimit;
        _postsEnabled = _client.PostsEnabled;
        _postStorageMegabytes = _client.PostStorageMegabytes;
    }

    private string PostStorageHelp => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"Used now: {_client!.PostImageBytes / 1024d / 1024d:0.0} MB. Leave empty for the default, {PostSettings.StorageMegabytes} MB.");

    private static string AccountState(AdminAccountInfo account) => account switch
    {
        { IsLockedOut: true } => "Locked for a few minutes",
        { HasPassword: false } => "Invite not accepted yet",
        { HasAuthenticator: false } => "Authenticator not set up",
        _ => "Active",
    };

    private Task SaveSettingsAsync() =>
        RunAsync(() => Settings.UpdateAsync(new UpdateClientRequest(ClientId, _name, _timeZone ?? "", _currency, _branchLimit, _graceDays, _staffLimit), CancellationToken.None), "Settings saved.");

    private Task SaveModulesAsync() =>
        RunAsync(() => Settings.UpdatePostsModuleAsync(ClientId, _postsEnabled, _postStorageMegabytes, CancellationToken.None), "Modules saved.");

    private async Task ChangeStatusAsync(ClientStatus status)
    {
        var (title, message) = status switch
        {
            ClientStatus.Suspended => ("Suspend client?", "The owner and branch managers will be signed out within a minute and cannot sign in. Nothing is deleted."),
            ClientStatus.Cancelled => ("Mark as cancelled?", $"The owner and branch managers cannot sign in. Nothing is deleted yet; you can reactivate the client later. After {Client.DataKeptAfterCancelledDays} days you can erase its data."),
            _ => ("Reactivate client?", "The owner and branch managers can sign in again."),
        };

        if (await Dialogs.ShowMessageBoxAsync(title, message, yesText: "Yes", cancelText: "Cancel") == true)
        {
            await RunAsync(() => Settings.ChangeStatusAsync(ClientId, status, CancellationToken.None), $"The client is now {status.ToString().ToLowerInvariant()}.");
        }
    }

    private Task AddDomainAsync() =>
        RunAsync(async () =>
        {
            var result = await Domains.AddAsync(ClientId, _newHostname ?? "", CancellationToken.None);
            if (result.Succeeded)
            {
                _newHostname = null;
            }

            return result;
        }, "The domain was added. Mark it verified once its DNS is set.");

    private Task DomainActionAsync(Func<Guid, Guid, CancellationToken, Task<Result>> action, Guid domainId, string success) =>
        RunAsync(() => action(ClientId, domainId, CancellationToken.None), success);

    private Task VerifyDomainAsync(ClientDomainInfo domain) =>
        DomainActionAsync(Domains.VerifyAsync, domain.Id, $"{domain.Hostname} is verified.");

    private Task MakePrimaryAsync(ClientDomainInfo domain) =>
        DomainActionAsync(Domains.MakePrimaryAsync, domain.Id, $"{domain.Hostname} is now the main address.");

    private Task ResendInviteAsync(AdminAccountInfo account) =>
        AccountActionAsync(AccountsHandler.ResendInviteAsync, account.Id, "The invite was sent again.");

    private async Task RemoveDomainAsync(ClientDomainInfo domain)
    {
        if (await Dialogs.ShowMessageBoxAsync("Remove address?", $"{domain.Hostname} will stop showing this client's site.", yesText: "Remove", cancelText: "Cancel") == true)
        {
            await DomainActionAsync(Domains.RemoveAsync, domain.Id, $"{domain.Hostname} was removed.");
        }
    }

    private Task AccountActionAsync(Func<Guid, CancellationToken, Task<Result>> action, Guid userId, string success) =>
        RunAsync(() => action(userId, CancellationToken.None), success);

    private async Task ResetAuthenticatorAsync(AdminAccountInfo account)
    {
        var message = $"{account.FullName} will be signed out and must set up their authenticator again at the next sign-in. Do this only after confirming who is asking.";
        if (await Dialogs.ShowMessageBoxAsync("Reset authenticator?", message, yesText: "Reset", cancelText: "Cancel") == true)
        {
            await AccountActionAsync(AccountsHandler.ResetAuthenticatorAsync, account.Id, "The authenticator was reset.");
        }
    }

    private Task InviteOwnerAsync() =>
        RunAsync(async () =>
        {
            var result = await AccountsHandler.InviteOwnerAsync(ClientId, _ownerName ?? "", _ownerEmail ?? "", CancellationToken.None);
            if (result.Succeeded)
            {
                _ownerName = _ownerEmail = null;
            }

            return result;
        }, "The owner was invited by email.");

    private async Task EraseDataAsync()
    {
        var parameters = new DialogParameters { [nameof(EraseClientDataDialog.ClientId)] = ClientId, [nameof(EraseClientDataDialog.ClientName)] = _client!.Name };
        var dialog = await Dialogs.ShowAsync<EraseClientDataDialog>("Erase this client's data?", parameters);
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The client's data was erased.", Severity.Success);
            await LoadAsync();
        }
    }

    private async Task RunAsync(Func<Task<Result>> action, string success)
    {
        _busy = true;
        try
        {
            var result = await action();
            Snackbar.Add(result.Succeeded ? success : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }
}
