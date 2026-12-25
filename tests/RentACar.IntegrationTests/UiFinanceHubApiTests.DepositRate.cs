namespace RentACar.IntegrationTests;

public sealed partial class UiFinanceHubApiTests
{
    /// <summary>A deposit is refunded at its taking rate, so the web must not ask for a daily rate that does not exist.</summary>
    [Theory]
    [InlineData("iade")]
    [InlineData("mahsup")]
    [InlineData("irat")]
    public async Task Deposit_outflow_needs_no_daily_rate_on_the_web(string operation)
    {
        var e = await SetupAsync();
        var s = await LoginAsync(e, Who.Accountant);
        await IdOf(await PostAsync(s, "/depozito/al", new { cariId = e.CustomerA, tutar = 100m, doviz = "SEK", kur = 4m, hesap = "Kasa" }, NewKey()));

        await Ok(await PostAsync(s, "/depozito/" + operation, new { cariId = e.CustomerA, tutar = 100m, doviz = "SEK", hesap = "Kasa" }, NewKey()));

        // By hand: 100 SEK x 4 = 400 in, 400 out.
        var held = await Ok(await GetAsync(s, $"/cariler/{e.CustomerA}/bakiye"));
        Assert.Equal(0m, held.GetProperty("depozitoBakiye").GetDecimal());
    }
}
