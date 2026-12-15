// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.IO;
using System.Text.Json;
using ClassicUO.Utility.Logging;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Configuration
{
    internal static class ProfileManager
    {
        public static Profile CurrentProfile { get; private set; }
        public static string ProfilePath { get; private set; }
         // MobileUO: added variable
        public static System.Action ProfileLoaded;

        // Only the automation/shortcut settings drive the checkpoint. Runtime
        // combat state and UI frames never cause profile disk writes.
        private static string _lastSavedAutomation;
        private static long _nextAutomationCheck;
        private static string _rootPath;
        private static string RootPath
        {
            get
            {
                if (string.IsNullOrEmpty(_rootPath))
                {
                    if (string.IsNullOrWhiteSpace(Settings.GlobalSettings.ProfilesPath))
                    {
                        _rootPath = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Profiles");
                    }
                    else
                    {
                        _rootPath = Settings.GlobalSettings.ProfilesPath;
                    }
                }

                return _rootPath;
            }
        }

        public static void Load(string servername, string username, string charactername)
        {
            string path = FileSystemHelper.CreateFolderIfNotExists(RootPath, username, servername, charactername);
            string fileToLoad = Path.Combine(path, "profile.json");

            ProfilePath = path;
            CurrentProfile = ConfigurationResolver.Load<Profile>(fileToLoad, ProfileJsonContext.DefaultToUse.Profile) ?? NewFromDefault();

            CurrentProfile.Username = username;
            CurrentProfile.ServerName = servername;
            CurrentProfile.CharacterName = charactername;

            ValidateFields(CurrentProfile);
            _lastSavedAutomation = null;
            _nextAutomationCheck = 0;

            // MobileUO: added invoke
            ProfileLoaded?.Invoke();
        }

        public static void SetProfileAsDefault(Profile profile)
        {
            profile.SaveAs(RootPath, "default.json");
        }

        public static Profile NewFromDefault()
        {
            return ConfigurationResolver.Load<Profile>(Path.Combine(RootPath, "default.json"), ProfileJsonContext.DefaultToUse.Profile) ?? new Profile();
        }

        private static void ValidateFields(Profile profile)
        {
            if (profile == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(profile.ServerName))
            {
                throw new InvalidDataException();
            }

            if (string.IsNullOrEmpty(profile.Username))
            {
                throw new InvalidDataException();
            }

            if (string.IsNullOrEmpty(profile.CharacterName))
            {
                throw new InvalidDataException();
            }

            if (profile.WindowClientBounds.X < 600)
            {
                profile.WindowClientBounds = new Point(600, profile.WindowClientBounds.Y);
            }

            if (profile.WindowClientBounds.Y < 480)
            {
                profile.WindowClientBounds = new Point(profile.WindowClientBounds.X, 480);
            }
        }

        private static string AutomationFingerprint(Profile profile)
        {
            string settings = JsonSerializer.Serialize(profile.AutoHunt, ProfileJsonContext.DefaultToUse.AutoHuntSettings);
            return settings + "|" + string.Join(",", profile.MobileQuickSlots ?? Array.Empty<int>())
                + "|" + profile.MobileQuickSlotsX + "|" + profile.MobileQuickSlotsY;
        }

        public static void SaveAutomationSettingsIfChanged(bool immediate = false)
        {
            Profile profile = CurrentProfile;
            string folder = ProfilePath;
            if (profile == null || string.IsNullOrEmpty(folder))
                return;

            long now = DateTime.UtcNow.Ticks;
            if (!immediate && now < _nextAutomationCheck)
                return;
            _nextAutomationCheck = now + TimeSpan.TicksPerSecond * 2;

            string temporary = Path.Combine(folder, "profile.automation.tmp");
            try
            {
                string fingerprint = AutomationFingerprint(profile);
                if (string.Equals(fingerprint, _lastSavedAutomation, StringComparison.Ordinal))
                    return;

                string file = Path.Combine(folder, "profile.json");
                Directory.CreateDirectory(folder);
                // Serialize to a separate file first, then replace the profile.
                // Never truncate a valid profile merely to check for changes.
                File.WriteAllText(temporary, JsonSerializer.Serialize(profile, ProfileJsonContext.DefaultToUse.Profile));
                if (File.Exists(file))
                {
                    try
                    {
                        File.Replace(temporary, file, null);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        // Some Unity targets do not expose atomic replacement.
                        // Preserve the existing profile before using the supported copy API.
                        File.Copy(file, Path.Combine(folder, "profile.automation.bak"), true);
                        File.Copy(temporary, file, true);
                        File.Delete(temporary);
                    }
                }
                else
                {
                    File.Move(temporary, file);
                }

                _lastSavedAutomation = fingerprint;
            }
            catch (Exception ex)
            {
                // Do not mark the settings as saved. Retry on the next checkpoint.
                Log.Error("Automation profile save failed: " + ex.Message);
            }
        }

        public static void UnLoadProfile()
        {
            CurrentProfile = null;
            _lastSavedAutomation = null;
            _nextAutomationCheck = 0;
        }
    }
}
