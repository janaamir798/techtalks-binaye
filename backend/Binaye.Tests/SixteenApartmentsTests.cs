using Binaye.Tests.Infrastructure;

namespace Binaye.Tests;

/// <summary>
/// Story 7.7 (project proposal, PRD §2.3): a full month of a 16-apartment building must match a
/// reference spreadsheet to the cent. Excel calculated the expected values with its own formulas in
/// docs/verification/16-apartments.xlsx, so this compares two independent calculations.
/// </summary>
public class SixteenApartmentsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly (string Category, string Amount, string Date)[] Expenses =
    [
        ("Cleaning", "185.00", "2026-11-03"), ("Elevator", "240.75", "2026-11-06"), ("WaterPump", "96.40", "2026-11-11"),
        ("Diesel", "1312.35", "2026-11-14"), ("Other", "55.10", "2026-11-20"), ("Repairs", "78.99", "2026-11-25")
    ];

    private sealed record Row(string Number, int Units, long[] Shares, long Charged, long Paid, long Balance);

    private static List<Row> ReadSpreadsheet() =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "16-apartments.csv"))
            .Skip(2) // comment + column names
            .Select(line => line.Split(',').Select(long.Parse).ToArray())
            .Select(v => new Row(v[0].ToString(), (int)v[1], v[2..8], v[8], v[9], v[10]))
            .ToList();

    [Fact]
    public async Task A_full_month_matches_the_reference_spreadsheet_to_the_cent()
    {
        var expected = ReadSpreadsheet();
        Assert.Equal(16, expected.Count);
        var (client, _) = await factory.CreateTreasurerClientAsync();
        var ids = new Dictionary<string, Guid>();
        foreach (var row in Enumerable.Reverse(expected)) // the order of entry must not matter
            ids[row.Number] = await client.AddApartment(row.Number, row.Units);
        var expenseIds = new List<Guid>();
        foreach (var (category, amount, date) in Expenses)
            expenseIds.Add(await client.AddExpense(amount, date, category));

        var dues = await (await client.Generate()).Data();

        Assert.Equal(expected.Select(r => (r.Number, r.Charged)), dues.GetProperty("charges").EnumerateArray()
            .Select(c => (c.GetProperty("apartmentNumber").GetString()!, c.GetProperty("amountCents").GetInt64())));

        foreach (var row in expected.Where(r => r.Paid > 0))
            await (await client.Pay(ids[row.Number], row.Paid)).Data();
        await (await client.Reverse("expenses", expenseIds[^1])).Data(); // Repairs was a mistake

        long activeCharges = 0;
        foreach (var row in expected)
        {
            var statement = await client.Statement(ids[row.Number]);
            var entries = statement.GetProperty("entries").EnumerateArray().ToList();
            var shares = entries.Where(e => e.GetProperty("type").GetString() == "Charge")
                .ToDictionary(e => e.GetProperty("expense").GetProperty("category").GetString()!, e => e.GetProperty("amountCents").GetInt64());
            Assert.Equal(row.Shares, Expenses.Select(e => shares[e.Category]));
            Assert.Equal(row.Balance, statement.GetProperty("balanceCents").GetInt64());
            activeCharges += row.Shares[..5].Sum();
        }

        Assert.Equal(188960, activeCharges); // $1,889.60 = the five active expenses
    }
}
