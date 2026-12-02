using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EllieAppointment.Infrastructure.Persistence;

/// <summary>
/// Tells PostgreSQL which client an <see cref="AppDbContext"/> connection works for, so row-level security can
/// enforce it. Runs on every open, including when a pooled connection is reused, and writes an empty value when
/// there is no client, so a connection never keeps the previous user's client.
/// </summary>
internal sealed class ClientConnectionInterceptor : DbConnectionInterceptor
{
    /// <summary>Matches <c>ClientIsolation.ClientSetting</c> in the Migrations project.</summary>
    public const string ClientSetting = "app.client_id";

    public static ClientConnectionInterceptor Instance { get; } = new();

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateSetClientCommand(connection, eventData);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = CreateSetClientCommand(connection, eventData);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DbCommand CreateSetClientCommand(DbConnection connection, ConnectionEndEventData eventData)
    {
        var clientId = (eventData.Context as AppDbContext)?.ClientId;

        var command = connection.CreateCommand();
        command.CommandText = $"SELECT set_config('{ClientSetting}', @client_id, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "client_id";
        parameter.Value = clientId?.ToString() ?? "";
        command.Parameters.Add(parameter);
        return command;
    }
}
