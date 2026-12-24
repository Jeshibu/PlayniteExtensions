using GamesSizeCalculator.Steam.Services;
using System.IO;
using System.Threading.Tasks;

namespace GamesSizeCalculator.Tests.Steam;

internal class FakeSteamApiClient : ISteamApiClient
{
    public bool IsLoggedIn { get; set; }

    public async Task<SteamKit2.EResult> Connect()
    {
        return SteamKit2.EResult.OK;
    }

    public void Dispose()
    {
        Logout();
    }

    public async Task<SteamKit2.KeyValue> GetProductInfo(uint id)
    {
        string fileContent = File.ReadAllText($"./Steam/{id}.json");
        var output = Newtonsoft.Json.JsonConvert.DeserializeObject<SteamKit2.KeyValue>(fileContent);
        return output;
    }

    public void Login()
    {
        IsLoggedIn = true;
    }

    public void Logout()
    {
        IsLoggedIn = false;
    }
}
