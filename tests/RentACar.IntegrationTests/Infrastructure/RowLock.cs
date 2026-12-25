using Npgsql;

namespace RentACar.IntegrationTests.Infrastructure;

/// <summary>Başka oturumun satır kilidi: uç okur, yazarken bekler; sonra kilit bırakılır (yarış sırası belirli).</summary>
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
            if (request.IsCompleted) Assert.Fail($"İstek kilidi beklemeden bitti: {await (await request).Content.ReadAsStringAsync()}");
            // pg_stat_activity işlem içinde ilk okumada donar; pg_locks canlıdır.
            await using var cmd = new NpgsqlCommand(
                "SELECT count(*) FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))", conn, tx);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0) return;
            await Task.Delay(50);
        }
        Assert.Fail("İstek satır kilidinde beklemeye geçmedi.");
    }

    public Task CommitAsync() => tx.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        await tx.DisposeAsync();
        await conn.DisposeAsync();
    }
}
