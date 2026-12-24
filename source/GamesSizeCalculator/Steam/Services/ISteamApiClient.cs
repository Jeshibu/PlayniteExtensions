using SteamKit2;
using System;
using System.Threading.Tasks;

namespace GamesSizeCalculator.Steam.Services;

public interface ISteamApiClient : IDisposable
{
    bool IsLoggedIn { get; }

    Task<KeyValue> GetProductInfo(uint id);
    void Login();
}
