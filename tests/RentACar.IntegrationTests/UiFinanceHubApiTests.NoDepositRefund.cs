using System.Net;

namespace RentACar.IntegrationTests;

public sealed partial class UiFinanceHubApiTests
{
    /// <summary>The customer never left a deposit: no typed rate may let dollars leave the cash box as a deposit refund.</summary>
    [Fact]
    public async Task Deposit_refund_without_a_deposit_is_refused_at_any_typed_rate()
    {
        var e = await SetupAsync();
        var s = await LoginAsync(e, Who.Accountant);
        var answers = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var r = await PostAsync(s, "/depozito/iade", new { cariId = e.CustomerA, tutar = 4999m, doviz = "USD", kur = 0.000001m, hesap = "Kasa" }, NewKey());
            answers.Add($"4999 USD: {(int)r.StatusCode}");
        }
        var forfeit = await PostAsync(s, "/depozito/irat", new { cariId = e.CustomerB, tutar = 1000m, doviz = "USD", kur = 0.0000001m }, NewKey());
        answers.Add($"forfeit 1000 USD: {(int)forfeit.StatusCode}" + (forfeit.StatusCode == HttpStatusCode.OK
            ? " @" + (await LedgerAsync(e, await IdOf(forfeit)))[0].Amount.Rate : ""));
        Assert.True(answers.Count == 4 && answers.All(a => a.EndsWith(": 400", StringComparison.Ordinal)), string.Join("\n", answers));
    }
}
