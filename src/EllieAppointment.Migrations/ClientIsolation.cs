using Microsoft.EntityFrameworkCore.Migrations;

namespace EllieAppointment.Migrations;

/// <summary>
/// PostgreSQL row-level security, the second isolation layer behind the EF Core query filters.
/// <para>
/// The running app connects with two roles named after the database, so environments that share a server
/// (<c>ellieappointment_dev</c>, <c>ellieappointment_prod</c>) never share a login:
/// <c>{database}_app</c> sees only the client set on its connection (<c>app.client_id</c>, set by the app on every
/// connection open), and <c>{database}_system</c> sees every client and is used only where code asks for system access.
/// Neither owns the tables or may bypass row-level security; the migration role owns them.
/// </para>
/// <para>
/// Every new table calls <see cref="EnableClientIsolation"/> in the migration that creates it; an integration test
/// fails for any table without it.
/// </para>
/// </summary>
public static class ClientIsolation
{
    public const string ClientSetting = "app.client_id";

    private const string DeclareRoles = """
        app_role text := current_database() || '_app';
        system_role text := current_database() || '_system';
        """;

    /// <summary>
    /// Creates the app and system roles without a login (the setup script or deployment sets their passwords),
    /// lets them connect, and creates <c>app_current_client_id()</c>, which the policies compare against.
    /// </summary>
    public static void CreateClientIsolationRoles(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                IF length(system_role) > 63 THEN
                    RAISE EXCEPTION 'Database name % is too long for its role names (63 characters at most)', current_database();
                END IF;

                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = app_role) THEN
                    EXECUTE format('CREATE ROLE %I NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE', app_role);
                END IF;

                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = system_role) THEN
                    EXECUTE format('CREATE ROLE %I NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE', system_role);
                END IF;

                EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I, %I', current_database(), app_role, system_role);
                EXECUTE format('GRANT USAGE ON SCHEMA public TO %I, %I', app_role, system_role);
            END
            $$;
            """);

        // An unset or empty setting gives NULL, which equals nothing: no client, no rows.
        migrationBuilder.Sql($"""
            CREATE FUNCTION app_current_client_id() RETURNS uuid
                LANGUAGE sql STABLE
                AS $$ SELECT NULLIF(current_setting('{ClientSetting}', true), '')::uuid $$;
            """);
    }

    /// <summary>
    /// Removes what <see cref="CreateClientIsolationRoles"/> granted. The roles stay: they are server-wide and
    /// carry passwords set outside migrations.
    /// </summary>
    public static void DropClientIsolationRoles(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP FUNCTION app_current_client_id();");
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('REVOKE USAGE ON SCHEMA public FROM %I, %I', app_role, system_role);
                EXECUTE format('REVOKE CONNECT ON DATABASE %I FROM %I, %I', current_database(), app_role, system_role);
            END
            $$;
            """);
    }

    /// <summary>
    /// Turns on row-level security for a table: the app role reaches only rows of the current client, the system
    /// role reaches all rows. Rows written by the app role must belong to the current client.
    /// </summary>
    /// <param name="migrationBuilder">The migration.</param>
    /// <param name="table">The table name.</param>
    /// <param name="clientColumn">The column holding the client ID (<c>id</c> for the clients table itself).</param>
    /// <param name="appCanWrite">False when the app role may only read the table (rows changed by super-admin only).</param>
    public static void EnableClientIsolation(this MigrationBuilder migrationBuilder, string table, string clientColumn = "client_id", bool appCanWrite = true)
    {
        var appPrivileges = appCanWrite ? "SELECT, INSERT, UPDATE, DELETE" : "SELECT";

        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('GRANT {appPrivileges} ON %I TO %I', '{table}', app_role);
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON %I TO %I', '{table}', system_role);

                EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', '{table}');
                EXECUTE format(
                    'CREATE POLICY client_isolation ON %I TO %I USING (%I = app_current_client_id()) WITH CHECK (%I = app_current_client_id())',
                    '{table}', app_role, '{clientColumn}', '{clientColumn}');
                EXECUTE format('CREATE POLICY system_access ON %I TO %I USING (true) WITH CHECK (true)', '{table}', system_role);
            END
            $$;
            """);
    }

    /// <summary>
    /// For a table without a client column that the app role must never reach, such as users' authenticator keys
    /// and recovery codes: row-level security on, the system role reaches every row, the app role gets no privileges.
    /// </summary>
    public static void EnableSystemOnlyAccess(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON %I TO %I', '{table}', system_role);
                EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', '{table}');
                EXECUTE format('CREATE POLICY system_access ON %I TO %I USING (true) WITH CHECK (true)', '{table}', system_role);
            END
            $$;
            """);
    }

    /// <summary>
    /// For a log that must never be rewritten: after <see cref="EnableSystemOnlyAccess"/>, takes away the system
    /// role's right to change or delete rows, so entries can only be added and read.
    /// </summary>
    public static void MakeAppendOnly(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('REVOKE UPDATE, DELETE, TRUNCATE ON %I FROM %I', '{table}', system_role);
            END
            $$;
            """);
    }

    public static void DisableSystemOnlyAccess(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('DROP POLICY system_access ON %I', '{table}');
                EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', '{table}');
                EXECUTE format('REVOKE ALL ON %I FROM %I', '{table}', system_role);
            END
            $$;
            """);
    }

    public static void DisableClientIsolation(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"""
            DO $$
            DECLARE
                {DeclareRoles}
            BEGIN
                EXECUTE format('DROP POLICY system_access ON %I', '{table}');
                EXECUTE format('DROP POLICY client_isolation ON %I', '{table}');
                EXECUTE format('ALTER TABLE %I DISABLE ROW LEVEL SECURITY', '{table}');
                EXECUTE format('REVOKE ALL ON %I FROM %I, %I', '{table}', app_role, system_role);
            END
            $$;
            """);
    }
}
