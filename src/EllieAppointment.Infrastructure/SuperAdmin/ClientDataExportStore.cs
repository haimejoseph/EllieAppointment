using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.SuperAdmin;

/// <summary>Reads one client's data through system access: the super-admin works outside any client.</summary>
public sealed class ClientDataExportStore(ISystemDbContextFactory contextFactory) : IClientDataExportStore
{
    public async Task<ClientExportData?> LoadAsync(Guid clientId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await context.Clients.AsNoTracking().SingleOrDefaultAsync(client => client.Id == clientId, cancellationToken) is not { } client)
        {
            return null;
        }

        var branches = await context.Branches.AsNoTracking().Where(branch => branch.ClientId == clientId).OrderBy(branch => branch.Name).ToListAsync(cancellationToken);
        var staffNames = await context.Staff.AsNoTracking().Where(member => member.ClientId == clientId).ToDictionaryAsync(member => member.Id, member => member.Name, cancellationToken);
        var customers = await context.Customers.AsNoTracking().Where(customer => customer.ClientId == clientId).OrderBy(customer => customer.Name).ToListAsync(cancellationToken);
        var appointments = await context.Appointments.AsNoTracking()
            .Include(appointment => appointment.Services)
            .Where(appointment => appointment.ClientId == clientId)
            .OrderBy(appointment => appointment.StartUtc)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var branchNames = branches.ToDictionary(branch => branch.Id, branch => branch.Name);

        return new ClientExportData(
            client.Name,
            client.Slug,
            client.TimeZone,
            client.Currency,
            branches.Select(branch => new BranchExportRow(
                branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email, branch.IsActive, branch.CreatedUtc)).ToList(),
            customers.Select(customer => new CustomerExportRow(customer.Name, customer.Email, customer.Mobile, customer.CreatedUtc)).ToList(),
            appointments.Select(appointment => new AppointmentExportRow(
                appointment.StartUtc,
                appointment.EndUtc,
                appointment.Status,
                appointment.CancelledBy,
                branchNames.GetValueOrDefault(appointment.BranchId, ""),
                appointment.Services.FirstOrDefault()?.ServiceName ?? "",
                appointment.Services.FirstOrDefault()?.Price,
                staffNames.GetValueOrDefault(appointment.StaffId, ""),
                appointment.CustomerName,
                appointment.CustomerEmail,
                appointment.CustomerMobile,
                appointment.Notes,
                appointment.CreatedUtc,
                appointment.FollowUp)).ToList());
    }
}
