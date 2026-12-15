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
            CurrentProfile = LoadProfileWithRecovery(fileToLoad);
            if (CurrentProfile == null)
            {
                CurrentProfile = NewFromDefault();
                if (CurrentProfile.AutoHunt != null)
                {
                    CurrentProfile.AutoHunt.SelectedPetSerials?.Clear();
                    CurrentProfile.AutoHunt.PetSelectionConfigured = false;
                    CurrentProfile.AutoHunt.HasCenter = false;
                    CurrentProfile.AutoHunt.CenterMap = -1;
                    CurrentProfile.AutoHunt.InstrumentSerial = 0;
                    CurrentProfile.AutoHunt.BackupInstrumentSerial = 0;
                }
                CurrentProfile.MobileQuickSlots = new int[8];
                CurrentProfile.MobileQuickSlotsX = CurrentProfile.MobileQuickSlotsY = -1;
            }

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
            return TryReadProfile(Path.Combine(RootPath, "default.json")) ?? new Profile();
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

            if (profile.AutoHunt == null) profile.AutoHunt = new AutoHuntSettings();
            if (profile.MobileQuickSlots == null || profile.MobileQuickSlots.Length != 8)
            {
                var slots = new int[8];
                if (profile.MobileQuickSlots != null)
                    Array.Copy(profile.MobileQuickSlots, slots, Math.Min(8, profile.MobileQuickSlots.Length));
                profile.MobileQuickSlots = slots;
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

        private static Profile TryReadProfile(string file)
        {
            if (!File.Exists(file)) return null;
            try { return JsonSerializer.Deserialize(File.ReadAllText(file), ProfileJsonContext.DefaultToUse.Profile); }
            catch (JsonException)
            {
                try { return ConfigurationResolver.Load<Profile>(file, ProfileJsonContext.DefaultToUse.Profile); }
                catch (Exception ex) { Log.Error("Profile read failed: " + ex.Message); }
            }
            catch (Exception ex) { Log.Error("Profile read failed: " + ex.Message); }
            return null;
        }

        private static Profile LoadProfileWithRecovery(string file)
        {
            Profile profile = TryReadProfile(file);
            string folder = Path.GetDirectoryName(file);
            string temporary = Path.Combine(folder, "profile.automation.tmp");
            if (profile != null)
            {
                if (File.Exists(temporary) && File.GetLastWriteTimeUtc(temporary) > File.GetLastWriteTimeUtc(file))
                {
                    Profile newer = TryReadProfile(temporary);
                    if (newer != null) return newer;
                }
                return profile;
            }
            profile = TryReadProfile(temporary)
                ?? TryReadProfile(Path.Combine(folder, "profile.automation.bak"));
            if (profile != null) Log.Warn("Recovered character profile from checkpoint.");
            return profile;
        }

        internal static void WriteProfileCheckpoint(Profile profile, string folder)
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "profile.json");
            string temporary = Path.Combine(folder, "profile.automation.tmp");
            string backup = Path.Combine(folder, "profile.automation.bak");
            if (TryReadProfile(temporary) != null
                && (!File.Exists(file) || File.GetLastWriteTimeUtc(temporary) > File.GetLastWriteTimeUtc(file) || TryReadProfile(file) == null))
                File.Copy(temporary, backup, true);
            else if (TryReadProfile(file) != null) File.Copy(file, backup, true);
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(profile, ProfileJsonContext.DefaultToUse.Profile));
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (!File.Exists(file)) File.Move(temporary, file);
            else
            {
                try { File.Replace(temporary, file, null); }
                catch (PlatformNotSupportedException) { File.Copy(temporary, file, true); File.Delete(temporary); }
                catch (IOException)
                {
                    if (!File.Exists(temporary)) throw;
                    File.Copy(temporary, file, true);
                    File.Delete(temporary);
                }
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

            try
            {
                string fingerprint = AutomationFingerprint(profile);
                if (string.Equals(fingerprint, _lastSavedAutomation, StringComparison.Ordinal))
                    return;
                WriteProfileCheckpoint(profile, folder);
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
            ProfilePath = null;
            _lastSavedAutomation = null;
            _nextAutomationCheck = 0;
        }
    }
}
