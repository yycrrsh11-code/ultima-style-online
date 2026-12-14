using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

public static class ServerConfigurationModel
{
    private const string serverConfigurationsKey = "server_configurations";
    private const string defaultConfigurationNameKey = "default_server_configuration";

    public static List<ServerConfiguration> ServerConfigurations;
    public static List<ServerConfiguration> SupportedServerConfigurations;
    
    private static ServerConfiguration activeConfiguration;
    public static ServerConfiguration ActiveConfiguration
    {
        get => activeConfiguration;
        set
        {
            activeConfiguration = value;
            ActiveConfigurationChanged?.Invoke();
        }
    }
    public static ServerConfiguration DefaultConfiguration { get; set; }

    public static Action ActiveConfigurationChanged;

    public static void Initialize(List<ServerConfiguration> serverConfigurations)
    {
        var json = PlayerPrefs.GetString(serverConfigurationsKey, string.Empty);
        try
        {
            ServerConfigurations = string.IsNullOrEmpty(json)
                ? new List<ServerConfiguration>()
                : JsonConvert.DeserializeObject<List<ServerConfiguration>>(json) ?? new List<ServerConfiguration>();
        }
        catch (JsonException exception)
        {
            // Keep the stored value for diagnosis; boot with the bundled shard.
            Debug.LogWarning($"Saved server list could not be read: {exception.Message}");
            ServerConfigurations = new List<ServerConfiguration>();
        }
        ServerConfigurations.RemoveAll(configuration => configuration == null);
        DefaultConfiguration = GetDefaultConfiguration();
        SupportedServerConfigurations = new List<ServerConfiguration>(serverConfigurations);
    }

    // The dedicated Android client opens the official shard, without requiring
    // users to add a server or re-download an existing local profile.
    public static ServerConfiguration GetDedicatedConfiguration()
    {
        const string name = "Ultima Style Online";
        var official = SupportedServerConfigurations?.FirstOrDefault(x => x.Name == name);
        if (official == null || ServerConfigurations == null)
            return null;

        var saved = ServerConfigurations.FirstOrDefault(x => x.Name == name);
        if (saved == null)
        {
            saved = official.Clone();
            // Reuse a manually named profile for this exact shard, if available.
            var existing = ServerConfigurations.FirstOrDefault(x =>
                string.Equals(x.UoServerUrl, official.UoServerUrl, StringComparison.OrdinalIgnoreCase) &&
                x.UoServerPort == official.UoServerPort &&
                string.Equals(x.FileDownloadServerUrl, official.FileDownloadServerUrl, StringComparison.OrdinalIgnoreCase) &&
                x.FileDownloadServerPort == official.FileDownloadServerPort &&
                x.ClientVersion == official.ClientVersion);
            if (existing != null)
                saved = existing;
            else
                AddServerConfiguration(saved);
        }

        bool sameFiles =
            string.Equals(saved.FileDownloadServerUrl, official.FileDownloadServerUrl, StringComparison.OrdinalIgnoreCase) &&
            saved.FileDownloadServerPort == official.FileDownloadServerPort &&
            saved.ClientVersion == official.ClientVersion;
        if (!sameFiles)
            saved.AllFilesDownloaded = false;
        saved.UoServerUrl = official.UoServerUrl;
        saved.UoServerPort = official.UoServerPort;
        saved.FileDownloadServerUrl = official.FileDownloadServerUrl;
        saved.FileDownloadServerPort = official.FileDownloadServerPort;
        saved.ClientVersion = official.ClientVersion;
        saved.UseEncryption = official.UseEncryption;
        saved.SupportedServer = true;
        DefaultConfiguration = saved;
        PlayerPrefs.SetString(defaultConfigurationNameKey, saved.Name);
        SaveServerConfigurations();
        return saved;
    }

    private static ServerConfiguration GetDefaultConfiguration()
    {
        var defaultConfigurationName = PlayerPrefs.GetString(defaultConfigurationNameKey, string.Empty);
        return ServerConfigurations.FirstOrDefault(x => x.Name == defaultConfigurationName);
    }

    public static void AddServerConfiguration(ServerConfiguration newConfiguration)
    {
        if (IsServerConfigurationNameValid(newConfiguration.Name) == false)
        {
            Debug.LogError($"Server configuration name {newConfiguration.Name} is not valid.");
            return;
        }
        ServerConfigurations.Add(newConfiguration);
        newConfiguration.CreateDirectoryToSaveFiles();
        SaveServerConfigurations();
    }

    public static bool IsServerConfigurationNameValid(string name)
    {
        return ServerConfigurations.All(x => x.Name != name);
    }

    public static void SaveServerConfigurations()
    {
        var json = JsonConvert.SerializeObject(ServerConfigurations);
        PlayerPrefs.SetString(serverConfigurationsKey, json);
        PlayerPrefs.Save();
    }

    private static string GetValidNewServerConfigurationName()
    {
        var name = "New Server Configuration";
        var validName = name;
        var index = 1;
        while (IsServerConfigurationNameValid(validName) == false && index < 1000)
        {
            validName = name + " " + index++;
        }

        return validName;
    }

    public static ServerConfiguration CreateNewServerConfiguration()
    {
        var newServerConfiguration = new ServerConfiguration
        {
            Name = GetValidNewServerConfigurationName()
        };

        return newServerConfiguration;
    }

    public static bool Contains(ServerConfiguration config)
    {
        return ServerConfigurations.Contains(config);
    }

    public static void DeleteConfiguration(ServerConfiguration config)
    {
        ServerConfigurations.Remove(config);
        var directoryInfo = new DirectoryInfo(config.GetPathToSaveFiles());
        if (directoryInfo.Exists)
        {
            directoryInfo.Delete(true);
        }
        SaveServerConfigurations();
    }

    public static void DeleteConfigurationFiles(ServerConfiguration config)
    {
        DeleteFilesOnDisk(config.GetPathToSaveFiles());

        config.AllFilesDownloaded = false;
        SaveServerConfigurations();
    }

    // Thread-safe: no Unity API calls
    public static void DeleteFilesOnDisk(string path)
    {
        var directoryInfo = new DirectoryInfo(path);

        if (directoryInfo.Exists)
        {
            foreach (var dir in directoryInfo.GetDirectories())
            {
                // Don't delete character profiles
                if (!dir.Name.Equals("Data", StringComparison.OrdinalIgnoreCase))
                {
                    dir.Delete(true);
                }
            }

            foreach (var file in directoryInfo.GetFiles())
            {
                file.Delete();
            }
        }
    }
}
