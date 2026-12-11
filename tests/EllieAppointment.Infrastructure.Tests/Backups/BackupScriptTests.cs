using DotNet.Testcontainers.Containers;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Tests.Appointments;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using EllieAppointment.Tests.Shared;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Backups;

/// <summary>
/// The backup scripts in <c>scripts/backup</c>, run inside the test server's container (the same postgres image the
/// backups use), against a database with the real migrations: a restore must bring back every row and file, the
/// row-level security, the grants, and the double-booking constraint.
/// </summary>
public sealed class BackupScriptTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly string _folder = $"/tmp/backup-{Guid.NewGuid():N}";

    [Fact]
    public async Task A_backup_restores_every_row_file_and_key_with_client_isolation_intact()
    {
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, _cancellationToken);
        await using var data = new DataAccess(database);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await AppointmentTestData.AddConfirmedAsync(data, clientA.Id, await CatalogIsolationTests.AddCatalogAsync(data, clientA.Id));
        await AppointmentTestData.AddConfirmedAsync(data, clientB.Id, await CatalogIsolationTests.AddCatalogAsync(data, clientB.Id));
        await data.CreateUserAsync(AccountKind.Owner, clientA.Id, _cancellationToken);
        await WriteFileAsync($"files/{clientA.Id}/staff/photo.jpg", [0xFF, 0xD8, 0xFF, 0xE0]);
        await WriteFileAsync($"files/{clientB.Id}/receipts/receipt.pdf", "%PDF-1.7"u8.ToArray());
        await WriteFileAsync("keys/key-1.xml", "<key />"u8.ToArray());
        var source = NameOf(database);
        var restored = $"{source}_restored";

        await RunAsync("backup.sh", Backup(source));
        var backup = await NewestBackupAsync();
        await RunAsync("restore.sh", Restore(restored, "restored"), backup);

        (await RowCountsAsync(restored)).Should().Equal(await RowCountsAsync(source));
        (await SchemaFactsAsync(restored)).Should().Equal(await SchemaFactsAsync(source));
        (await ExecAsync("diff", "-r", $"{_folder}/files", $"{_folder}/restored/files")).ExitCode.Should().Be(0);
        (await ExecAsync("diff", "-r", $"{_folder}/keys", $"{_folder}/restored/keys")).ExitCode.Should().Be(0);

        await using var app = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { Database = restored }.ConnectionString);
        await app.OpenAsync(_cancellationToken);
        await using (var setClient = new NpgsqlCommand($"SELECT set_config('app.client_id', '{clientA.Id}', false)", app))
        {
            await setClient.ExecuteScalarAsync(_cancellationToken);
        }

        (await QueryAsync<Guid>(app, "SELECT DISTINCT client_id FROM appointments")).Should().Equal([clientA.Id], "the app role still sees one client only");
        (await QueryAsync<Guid>(app, "SELECT DISTINCT client_id FROM customers")).Should().Equal([clientA.Id]);
    }

    [Fact]
    public async Task The_restore_check_restores_a_scratch_copy_compares_it_and_removes_it()
    {
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, _cancellationToken);
        await using var data = new DataAccess(database);
        await data.CreateClientAsync(_cancellationToken);
        await WriteFileAsync("files/a/b.jpg", [1, 2, 3]);
        await WriteFileAsync("keys/key-1.xml", "<key />"u8.ToArray());
        var source = NameOf(database);
        await RunAsync("backup.sh", Backup(source));

        var check = await RunAsync("restore-check.sh", Server(), await NewestBackupAsync());

        check.Stdout.Should().Contain("restore check: passed").And.Contain("check: files 1 ok").And.Contain("clients 1");
        (await QueryAsync<long>(source, $"SELECT count(*) FROM pg_database WHERE datname = '{source}_restorecheck'")).Should().Equal([0L]);
    }

    [Fact]
    public async Task A_restore_never_overwrites_and_refuses_a_damaged_backup()
    {
        var database = await TestDatabase.CreateAsync(postgres.ConnectionString, _cancellationToken);
        await WriteFileAsync("files/a/b.jpg", [1, 2, 3]);
        await WriteFileAsync("keys/key-1.xml", "<key />"u8.ToArray());
        var source = NameOf(database);
        await RunAsync("backup.sh", Backup(source));
        var backup = await NewestBackupAsync();

        (await RunFailingAsync("restore.sh", Restore(source, "restored"), backup)).Should().Contain($"database {source} already exists");
        (await RunFailingAsync("restore.sh", Restore($"{source}_new", "."), backup)).Should().Contain("is not empty");

        (await ExecAsync("sh", "-c", $"echo x >> {backup}/files.tar.gz")).ExitCode.Should().Be(0);
        (await RunFailingAsync("restore.sh", Restore($"{source}_new", "restored"), backup)).Should().Contain("damaged or incomplete");
        (await QueryAsync<long>(source, $"SELECT count(*) FROM pg_database WHERE datname = '{source}_new'")).Should().Equal([0L]);
    }

    [Fact]
    public async Task Pruning_keeps_the_newest_backups_and_the_first_of_recent_months_of_one_database_only()
    {
        string[] backups =
        [
            "shop-20260110T020000Z", "shop-20260120T020000Z",
            "shop-20260201T020000Z", "shop-20260215T020000Z",
            "shop-20260301T020000Z", "shop-20260302T020000Z", "shop-20260303T020000Z",
            "other-20260101T020000Z", ".partial-shop-20260304T020000Z",
        ];
        (await ExecAsync(["mkdir", "-p", .. backups.Select(name => $"{_folder}/backups/{name}")])).ExitCode.Should().Be(0);

        await RunAsync("prune.sh", new() { ["PGDATABASE"] = "shop", ["BACKUP_DIR"] = $"{_folder}/backups", ["KEEP_DAILY"] = "2", ["KEEP_MONTHLY"] = "2" });

        var left = await ExecAsync("ls", "-A", $"{_folder}/backups");
        left.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().BeEquivalentTo(
            "shop-20260201T020000Z", "shop-20260301T020000Z", "shop-20260302T020000Z", "shop-20260303T020000Z",
            "other-20260101T020000Z", ".partial-shop-20260304T020000Z");
    }

    private static string NameOf(TestDatabase database) => new NpgsqlConnectionStringBuilder(database.MigrationsConnectionString).Database!;

    /// <summary>The superuser login, as the scripts see the server from inside its container.</summary>
    private Dictionary<string, string> Server()
    {
        var server = new NpgsqlConnectionStringBuilder(postgres.ConnectionString);
        return new() { ["PGHOST"] = "localhost", ["PGPORT"] = "5432", ["PGUSER"] = server.Username!, ["PGPASSWORD"] = server.Password! };
    }

    private Dictionary<string, string> Backup(string database) => new(Server())
    {
        ["PGDATABASE"] = database,
        ["STORAGE_DIR"] = $"{_folder}/files",
        ["KEYS_DIR"] = $"{_folder}/keys",
        ["BACKUP_DIR"] = $"{_folder}/backups",
    };

    private Dictionary<string, string> Restore(string target, string into) => new(Server())
    {
        ["TARGET_DATABASE"] = target,
        ["STORAGE_DIR"] = $"{_folder}/{into}/files",
        ["KEYS_DIR"] = $"{_folder}/{into}/keys",
    };

    private async Task WriteFileAsync(string path, byte[] content) => await postgres.CopyAsync(content, $"{_folder}/{path}", _cancellationToken);

    private async Task<string> NewestBackupAsync()
    {
        var list = await ExecAsync("sh", "-c", $"ls -1 {_folder}/backups | tail -n 1");
        return $"{_folder}/backups/{list.Stdout.Trim()}";
    }

    private async Task<ExecResult> RunAsync(string script, Dictionary<string, string> environment, params string[] arguments)
    {
        var result = await RunScriptAsync(script, environment, arguments);
        result.ExitCode.Should().Be(0, $"{script} failed: {result.Stderr}");
        return result;
    }

    /// <summary>Runs a script that must fail; returns what it said.</summary>
    private async Task<string> RunFailingAsync(string script, Dictionary<string, string> environment, params string[] arguments)
    {
        var result = await RunScriptAsync(script, environment, arguments);
        result.ExitCode.Should().NotBe(0, script);
        return result.Stderr;
    }

    private async Task<ExecResult> RunScriptAsync(string script, Dictionary<string, string> environment, string[] arguments)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "backup"), "*.sh"))
        {
            await postgres.CopyAsync(await File.ReadAllBytesAsync(file, _cancellationToken), $"{_folder}/scripts/{Path.GetFileName(file)}", _cancellationToken);
        }

        return await ExecAsync(["env", .. environment.Select(pair => $"{pair.Key}={pair.Value}"), "sh", $"{_folder}/scripts/{script}", .. arguments]);
    }

    private Task<ExecResult> ExecAsync(params string[] command) => postgres.ExecAsync(command, _cancellationToken);

    private async Task<List<string>> RowCountsAsync(string database)
    {
        var tables = await QueryAsync<string>(database, "SELECT tablename FROM pg_tables WHERE schemaname = 'public' ORDER BY tablename");
        var counts = new List<string>();
        foreach (var table in tables)
        {
            var count = (await QueryAsync<long>(database, $"SELECT count(*) FROM \"{table}\""))[0];
            counts.Add($"{table} {count}");
        }

        return counts;
    }

    /// <summary>
    /// Everything isolation and double-booking protection rest on, as sorted lines that two databases can compare.
    /// Constraints and indexes go by name and kind: PostgreSQL prints a restored definition differently
    /// (<c>ANY (ARRAY[...])</c> casts) though it means the same.
    /// </summary>
    private Task<List<string>> SchemaFactsAsync(string database) => QueryAsync<string>(database, """
        SELECT 'policy ' || tablename || ' ' || policyname || ' ' || array_to_string(roles, ',') FROM pg_policies WHERE schemaname = 'public'
        UNION ALL SELECT 'row security ' || relname FROM pg_class WHERE relrowsecurity AND relnamespace = 'public'::regnamespace
        UNION ALL SELECT 'index ' || tablename || ' ' || indexname FROM pg_indexes WHERE schemaname = 'public'
        UNION ALL SELECT 'constraint ' || conrelid::regclass || ' ' || conname || ' ' || contype::text FROM pg_constraint WHERE connamespace = 'public'::regnamespace
        UNION ALL SELECT 'grant ' || table_name || ' ' || grantee || ' ' || privilege_type FROM information_schema.role_table_grants WHERE table_schema = 'public' AND grantee <> 'postgres'
        UNION ALL SELECT 'extension ' || extname FROM pg_extension
        UNION ALL SELECT 'function ' || proname FROM pg_proc WHERE pronamespace = 'public'::regnamespace
            AND NOT EXISTS (SELECT FROM pg_depend WHERE objid = pg_proc.oid AND deptype = 'e')
        ORDER BY 1
        """);

    private async Task<List<T>> QueryAsync<T>(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = database }.ConnectionString);
        await connection.OpenAsync(_cancellationToken);
        return await QueryAsync<T>(connection, sql);
    }

    private async Task<List<T>> QueryAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(_cancellationToken);
        var values = new List<T>();
        while (await reader.ReadAsync(_cancellationToken))
        {
            values.Add(reader.GetFieldValue<T>(0));
        }

        return values;
    }
}
