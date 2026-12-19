using Binaye.Tests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Tests;

/// <summary>Story 5.6: even direct SQL cannot change or remove a ledger entry (BR-05).</summary>
public class LedgerTriggerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("UPDATE LedgerEntries SET AmountCents = 1")]
    [InlineData("UPDATE LedgerEntries SET Description = 'changed'")]
    [InlineData("DELETE FROM LedgerEntries")]
    public async Task Direct_update_or_delete_fails_and_changes_nothing(string sql)
    {
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var apartment = await client.AddApartment("A");
        await client.AddExpense("100");
        await (await client.Generate()).Data();
        await using var db = factory.Database.CreateContext(null);

        var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(sql));

        Assert.Contains("append-only", error.Message);
        Assert.Equal(10000, await client.Balance(apartment));
    }
}
