using MobyGamesMetadata.Api;
using MobyGamesMetadata.Api.V2;
using Playnite.SDK;
using Playnite.SDK.Plugins;
using PlayniteExtensions.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Controls;

namespace MobyGamesMetadata;

public class MobyGamesMetadata : MetadataPlugin
{
    private readonly ILogger logger = LogManager.GetLogger();
    private MobyGamesApiClient apiClient;
    private MobyGamesApiClient ApiClient { get { return apiClient ??= new(settings?.Settings?.ApiKey); } }

    private MobyGamesMetadataSettingsViewModel settings { get; set; }

    public override Guid Id { get; } = Guid.Parse("5d65902f-9bd9-44f9-b647-04f349622bb8");

    public override List<MetadataField> SupportedFields
    {
        get
        {
            var fields = new List<MetadataField>();
            if (settings.Settings.DataSource.HasFlag(DataSource.Api))
            {
                fields.AddMissing([
                    MetadataField.Name,
                    MetadataField.Description,
                    MetadataField.ReleaseDate,
                    MetadataField.Genres,
                    MetadataField.Tags,
                    MetadataField.Platform,
                    MetadataField.Developers,
                    MetadataField.Publishers,
                    MetadataField.CoverImage,
                    MetadataField.BackgroundImage,
                    MetadataField.Links,
                ]);
            }
            if (settings.Settings.DataSource.HasFlag(DataSource.Scraping))
            {
                fields.AddMissing([
                    MetadataField.Name,
                    MetadataField.Description,
                    MetadataField.ReleaseDate,
                    MetadataField.Tags,
                    MetadataField.Platform,
                    MetadataField.Developers,
                    MetadataField.Publishers,
                    MetadataField.CoverImage,
                    MetadataField.CriticScore,
                    MetadataField.CommunityScore,
                    MetadataField.Series,
                ]);
            }
            return fields;
        }
    }

    public override string Name => "MobyGames";

    public MobyGamesMetadata(IPlayniteAPI api) : base(api)
    {
        settings = new MobyGamesMetadataSettingsViewModel(this);
        Properties = new MetadataPluginProperties { HasSettings = true };
    }

    public override OnDemandMetadataProvider GetMetadataProvider(MetadataRequestOptions options)
    {
        if (BlockMissingApiKey())
            return null;

        var platformUtility = new PlatformUtility(PlayniteApi);
        var scraper = new MobyGamesScraper(platformUtility, PlayniteApi.WebViews);
        var aggr = new MobyGamesGameSearchProvider(ApiClient, scraper, settings.Settings, platformUtility);
        return new MobyGamesMetadataProvider(options, this, aggr, platformUtility, settings.Settings);
    }

    public override ISettings GetSettings(bool firstRunSettings) => settings;

    public override UserControl GetSettingsView(bool firstRunSettings)
    {
        apiClient = null; //reset client api key
        return new MobyGamesMetadataSettingsView();
    }

    public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
    {
        if (PlayniteApi.ApplicationInfo.Mode == ApplicationMode.Fullscreen)
            yield break;

        if (settings.Settings.DataSource.HasFlag(DataSource.Api) || settings.Settings.DataSource.HasFlag(DataSource.Scraping))
            yield return new() { Description = "Import MobyGames genre/group", MenuSection = "@MobyGames", Action = _ => ImportGameProperty() };
    }

    public override IEnumerable<TopPanelItem> GetTopPanelItems()
    {
        if (!settings.Settings.ShowTopPanelButton)
            yield break;

        var assemblyLocation = Assembly.GetExecutingAssembly().Location;
        var iconPath = Path.Combine(Path.GetDirectoryName(assemblyLocation)!, "icon.png");
        yield return new()
        {
            Icon = iconPath,
            Visible = true,
            Title = "Import MobyGames genre/group",
            Activated = ImportGameProperty
        };
    }

    private void ImportGameProperty()
    {
        if (BlockMissingApiKey())
            return;

        var genreOption = new MessageBoxOption("Genres", isDefault: true);
        var groupOption = new MessageBoxOption("Groups");
        var cancelOption = new MessageBoxOption("Cancel", isCancel: true);

        var chosenOption = settings.Settings.DataSource switch
        {
            DataSource.Scraping => groupOption,
            DataSource.Api or DataSource.ApiAndScraping
                => PlayniteApi.Dialogs.ShowMessage("Assign one of the following to all your matching games:", "Bulk property import",
                                                    System.Windows.MessageBoxImage.Question, [genreOption, groupOption, cancelOption]),
            _ => null
        };
        if (chosenOption == null || chosenOption == cancelOption) return;

        var platformUtility = new PlatformUtility(PlayniteApi);
        var scraper = new MobyGamesScraper(platformUtility, PlayniteApi.WebViews);
        if (chosenOption == groupOption)
        {
            var groupManager = new MobyGamesGroupManager(this, PlayniteApi, ApiClient);

            if (settings.Settings.DataSource.HasFlag(DataSource.Api))
                groupManager.PromptGroupCacheRefresh();

            var searchProvider = new MobyGamesGroupSearchProvider(groupManager, ApiClient, scraper, settings.Settings, platformUtility);
            var extra = new MobyGamesBulkGroupAssigner(PlayniteApi, searchProvider, platformUtility, settings.Settings.MaxDegreeOfParallelism);
            extra.ImportGameProperty();
        }
        else if (chosenOption == genreOption)
        {
            var searchProvider = new MobyGamesGenreSearchProvider(ApiClient, scraper, settings.Settings, platformUtility);
            var extra = new MobyGamesBulkGenreAssigner(PlayniteApi, searchProvider, platformUtility, settings.Settings.MaxDegreeOfParallelism);
            extra.ImportGameProperty();
        }
    }

    private bool BlockMissingApiKey()
    {
        if (!settings.Settings.DataSource.HasFlag(DataSource.Api) || !string.IsNullOrWhiteSpace(settings.Settings.ApiKey))
            return false;

        PlayniteApi.Notifications.Add(new("mobygames-missing-api-key", "Missing MobyGames API key. Click here to add it.",
                                          NotificationType.Error, () => OpenSettingsView()));
        return true;
    }
}
