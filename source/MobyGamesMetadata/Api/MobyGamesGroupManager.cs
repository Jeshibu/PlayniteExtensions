using MobyGamesMetadata.Api.V2;
using Newtonsoft.Json;
using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;

namespace MobyGamesMetadata.Api;

public class MobyGamesGroupManager(MobyGamesMetadata plugin, IPlayniteAPI playniteApi, MobyGamesApiClient apiClient)
{
    private readonly ILogger logger = LogManager.GetLogger();
    private string GroupsFilePath => Path.Combine(plugin.GetPluginUserDataPath(), "groups.json");
    private static string FallbackGroupsFilePath => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "groups.json");

    public List<GameGroup> GetCachedGroups() => GetCache().Groups;

    public List<GameGroup> PromptGroupCacheRefresh()
    {
        var cache = GetCache();

        var lastUpdated = cache?.LastUpdated.ToString("g", CultureInfo.InvariantCulture) ?? "never";
        var yesButton = new MessageBoxOption("Yes");
        var noButton = new MessageBoxOption("No", isDefault: true);
        var cancelButton = new MessageBoxOption("Cancel", isCancel: true);
        var chosenOption = playniteApi.Dialogs.ShowMessage($"""
                                                            Groups cache last updated: {lastUpdated}. Do you want to fetch new groups first?
                                                            If you select 'no' only the cached {cache?.Groups?.Count ?? 0} groups will be available.
                                                            If you select 'yes' the cache will be updated first. This might take up to a few minutes.
                                                            """
                                                           , "Update groups?"
                                                           , MessageBoxImage.Question
                                                           , [yesButton, noButton, cancelButton]);

        if (chosenOption == null || chosenOption == cancelButton)
            return [];

        var groups = cache?.Groups ?? [];

        if (chosenOption == yesButton)
        {
            playniteApi.Dialogs.ActivateGlobalProgress(a =>
            {
                try
                {
                    groups = GetNewGameGroups(groups, a)?.ToList();
                    a.Text = "Saving groups cache…";
                    SaveCache(new GroupCache { Groups = groups, LastUpdated = DateTimeOffset.Now });
                }
                catch (Exception e)
                {
                    logger.Error(e, "Error getting/saving groups");
                }
            }, new GlobalProgressOptions("Fetching groups…", true) { IsIndeterminate = false });
        }

        return groups;
    }

    #region cache

    private GroupCache GetCache() => GetCache(GroupsFilePath) ?? GetCache(FallbackGroupsFilePath);

    private static GroupCache GetCache(string filePath)
    {
        return !File.Exists(filePath)
            ? null
            : JsonConvert.DeserializeObject<GroupCache>(File.ReadAllText(filePath, Encoding.UTF8));
    }

    private void SaveCache(GroupCache groupCache)
    {
        var content = JsonConvert.SerializeObject(groupCache, typeof(GroupCache), Formatting.Indented, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
        File.WriteAllText(GroupsFilePath, content, Encoding.UTF8);
    }

    private class GroupCache
    {
        public List<GameGroup> Groups { get; set; }
        public DateTimeOffset LastUpdated { get; set; }
    }

    #endregion cache

    #region download

    private IEnumerable<GameGroup> GetNewGameGroups(List<GameGroup> existingGroups, GlobalProgressActionArgs progressArgs = null)
    {
        var groupsById = existingGroups?.ToDictionary(x => x.group_id) ?? new();
        int offset = Math.Max(0, (groupsById.Count / MobyGamesApiClient.GroupPageSize - 2) * MobyGamesApiClient.GroupPageSize); //start 2 pages before the expected end of our collection to account for deleted groups shrinking the list
        var cancellationToken = progressArgs?.CancelToken ?? CancellationToken.None;
        const int approximateGroupCount = 300 * 50;
        progressArgs?.ProgressMaxValue = approximateGroupCount;

        List<GameGroup> chunk;

        do
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var timeLeftSeconds = MobyGamesApiClient.RequestDelaySeconds * (approximateGroupCount - offset) / MobyGamesApiClient.GroupPageSize;
            var timeLeft = TimeSpan.FromSeconds(timeLeftSeconds);
            progressArgs?.CurrentProgressValue = offset;
            progressArgs?.Text = $"""
                                  Downloading groups…
                                  Got {offset} of about {approximateGroupCount} groups.
                                  Estimated time left: {timeLeft:c}
                                  """;

            chunk = apiClient.GetGameGroupsPage(offset, cancellationToken);
            offset += MobyGamesApiClient.GroupPageSize;

            foreach (var group in chunk)
            {
                if (groupsById.ContainsKey(group.group_id))
                    logger.Info($"Group {group.group_id} <<{group.group_name}>> has already been added");
                else
                    groupsById.Add(group.group_id, group);
            }
        } while (chunk.Count > 0 && !cancellationToken.IsCancellationRequested);

        return groupsById.Values;
    }

    #endregion download
}
