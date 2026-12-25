using Npgsql;

namespace RentACar.IntegrationTests.Infrastructure;

/// <summary>Another session's row lock: the endpoint reads, then blocks on write until released (deterministic race order).</summary>
internal sealed class RowLock(NpgsqlConnection conn, NpgsqlTransaction tx) : IAsyncDisposable
{
    public static async Task<RowLock> BeginAsync(string connectionString, Guid tenant, string sql, Guid id)
    {
        var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        var tx = await conn.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", conn, tx))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteNonQueryAsync();
        }
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        return new RowLock(conn, tx);
    }

    public async Task WaitForBlockedAsync(Task<HttpResponseMessage> request)
    {
        for (var i = 0; i < 200; i++)
        {
            if (request.IsCompleted) Assert.Fail($"Request finished without waiting for the lock: {await (await request).Content.ReadAsStringAsync()}");
            // pg_stat_activity is frozen at first read inside a transaction; pg_locks is live.
            await using var cmd = new NpgsqlCommand(
                "SELECT count(*) FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))", conn, tx);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0) return;
            await Task.Delay(50);
        }
        Assert.Fail("Request never blocked on the row lock.");
    }

    public Task CommitAsync() => tx.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        await tx.DisposeAsync();
        await conn.DisposeAsync();
    }
}
