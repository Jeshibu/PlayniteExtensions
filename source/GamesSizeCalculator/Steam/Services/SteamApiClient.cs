using Playnite.SDK;
using SteamKit2;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GamesSizeCalculator.Steam.Services;

public class SteamApiClient : IDisposable, ISteamApiClient
{
    private readonly ILogger logger = LogManager.GetLogger();
    private readonly SteamClient steamClient;
    private readonly CallbackManager manager;
    private readonly SteamUser steamUser;
    private readonly SteamApps steamApps;
    private bool isRunning = false;
    private readonly ManualResetEvent loginFinished = new ManualResetEvent(false);

    public bool IsLoggedIn { get; private set; } = false;
    public DateTime LastUsed { get; set; } = DateTime.Now;

    public SteamApiClient()
    {
        var config = SteamConfiguration.Create(a => a.WithProtocolTypes(ProtocolTypes.WebSocket));
        steamClient = new SteamClient(config);
        manager = new CallbackManager( steamClient );
        steamUser = steamClient.GetHandler<SteamUser>()!;
        steamApps = steamClient.GetHandler<SteamApps>()!;
        manager.Subscribe<SteamClient.ConnectedCallback>(OnConnected);
        manager.Subscribe<SteamClient.DisconnectedCallback>(OnDisconnected);
        manager.Subscribe<SteamUser.LoggedOnCallback>(OnLoggedOn);
        manager.Subscribe<SteamUser.LoggedOffCallback>(OnLoggedOff);
        Login();
    }

    public void Dispose()
    {
        isRunning = false;
        loginFinished.Dispose();
        steamClient.Disconnect();
    }

    public void Login()
    {
        loginFinished.Reset();
        isRunning = true;
        steamClient.Connect();
        _ = Task.Run(() =>
        {
            while (isRunning)
                manager.RunWaitCallbacks();
        });

        if (!loginFinished.WaitOne(TimeSpan.FromSeconds(15)))
            logger.Error("Failed to log into Steam in timely manner.");
    }

    private void OnConnected(SteamClient.ConnectedCallback callback)
    {
        logger.Info("Steam client connected.");
        steamUser.LogOnAnonymous();
    }

    private void OnDisconnected(SteamClient.DisconnectedCallback callback)
    {
        logger.Info("Steam client disconnected.");
        IsLoggedIn = false;
        loginFinished.Reset();
    }

    private void OnLoggedOn(SteamUser.LoggedOnCallback callback)
    {
        if (callback.Result != EResult.OK)
        {
            logger.Error($"Steam login failed: {callback.Result}, {callback.ExtendedResult}");
            IsLoggedIn = false;
            loginFinished.Set();
            return;
        }

        logger.Info("Steam user logged in.");
        IsLoggedIn = true;
        loginFinished.Set();
    }

    private void OnLoggedOff(SteamUser.LoggedOffCallback callback)
    {
        logger.Info("Steam user logged out.");
        IsLoggedIn = false;
        loginFinished.Reset();
    }

    public async Task<KeyValue> GetProductInfo(uint appId)
    {
        if (!IsLoggedIn)
        {
            logger.Error($"Cannot get {appId} info, Steam not logged in.");
            return null;
        }

        LastUsed = DateTime.Now;
        var request = new SteamApps.PICSRequest(appId);
        var task = steamApps.PICSGetProductInfo([request], []);
        task.Timeout = TimeSpan.FromSeconds(10);
        var requestTask = await task;
        if (!requestTask.Results.HasItems())
            return null;

        if (requestTask.Results[0].Apps.TryGetValue(appId, out var info))
            return info.KeyValues;

        return null;
    }
}
