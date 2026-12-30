using Microsoft.Data.Sqlite;

namespace CaptionEngine;

// Per-device watermarks and the session total change in the same SQLite transaction.
public sealed class Ledger : IDisposable
{
    private readonly SqliteConnection db = new("Data Source=:memory:");
    private readonly object gate = new();
    static Ledger() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());

    public Ledger()
    {
        db.Open();
        using var create = db.CreateCommand();
        create.CommandText = """
            CREATE TABLE meter(device TEXT PRIMARY KEY, n INTEGER NOT NULL CHECK(n>=0));
            CREATE TABLE account(id INTEGER PRIMARY KEY, total INTEGER NOT NULL);
            INSERT INTO account VALUES(1,0);
            """;
        create.ExecuteNonQuery();
    }

    public long Apply(string device, int cumulative)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(device);
        ArgumentOutOfRangeException.ThrowIfNegative(cumulative);
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.Parameters.AddWithValue("$id", device);
            cmd.Parameters.AddWithValue("$n", cumulative);
            cmd.CommandText = """
                UPDATE account SET total = total + MAX(0, $n - COALESCE((SELECT n FROM meter WHERE device=$id),0))
                    WHERE id=1;
                INSERT INTO meter VALUES($id,$n) ON CONFLICT(device) DO UPDATE SET n=MAX(n,excluded.n);
                SELECT total FROM account WHERE id=1;
                """;
            long value = Convert.ToInt64(cmd.ExecuteScalar());
            tx.Commit();
            return value;
        }
    }

    public void Dispose() { lock (gate) db.Dispose(); }
}
