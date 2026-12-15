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
        private static readonly System.Diagnostics.Stopwatch SaveClock = System.Diagnostics.Stopwatch.StartNew();
        private static readonly object CheckpointLock = new object();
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

            lock (CheckpointLock)
            {
            Profile loaded = LoadProfileWithRecovery(fileToLoad);
            ProfilePath = path;
            CurrentProfile = loaded;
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
                CurrentProfile.MobileAttackMode = 0;
                CurrentProfile.MobileQuickSlots = new int[8];
                CurrentProfile.MobileQuickSlotsX = CurrentProfile.MobileQuickSlotsY = -1;
            }

            CurrentProfile.Username = username;
            CurrentProfile.ServerName = servername;
            CurrentProfile.CharacterName = charactername;

            ValidateFields(CurrentProfile);
            _lastSavedAutomation = null;
            _nextAutomationCheck = 0;
            }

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
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            try { return JsonSerializer.Deserialize(File.ReadAllText(file), ProfileJsonContext.DefaultToUse.Profile); }
            catch (JsonException)
            {
                try { return ConfigurationResolver.Load<Profile>(file, ProfileJsonContext.DefaultToUse.Profile); }
                catch (Exception ex) { Log.Error("Profile read failed: " + ex.Message); }
            }
            catch (Exception ex) { Log.Error("Profile read failed: " + ex.Message); }
            return null;
        }

        private static bool CheckpointIsAtLeastAsRecent(string candidate, string file)
        {
            try
            {
                return File.Exists(candidate) && (!File.Exists(file)
                    || File.GetLastWriteTimeUtc(candidate) >= File.GetLastWriteTimeUtc(file));
            }
            catch (Exception ex)
            {
                Log.Error("Checkpoint timestamp check failed: " + ex.Message);
                return false;
            }
        }

        private static Profile LoadProfileWithRecovery(string file)
        {
            Profile profile = TryReadProfile(file);
            string folder = Path.GetDirectoryName(file);
            string temporary = Path.Combine(folder, "profile.automation.tmp");
            if (profile != null)
            {
                if (CheckpointIsAtLeastAsRecent(temporary, file))
                {
                    Profile newer = TryReadProfile(temporary);
                    if (newer != null) return newer;
                }
                return profile;
            }
            profile = TryReadProfile(temporary);
            if (profile == null)
            {
                string backup = Path.Combine(folder, "profile.automation.bak");
                string staged = backup + ".new";
                profile = CheckpointIsAtLeastAsRecent(staged, backup)
                    ? TryReadProfile(staged) ?? TryReadProfile(backup)
                    : TryReadProfile(backup) ?? TryReadProfile(staged);
            }
            if (profile != null) Log.Warn("Recovered character profile from checkpoint.");
            return profile;
        }

        internal static void WriteProfileCheckpoint(Profile profile, string folder)
        {
            if (profile == null || string.IsNullOrEmpty(folder)) return;
            lock (CheckpointLock)
            {
                WriteProfileCheckpointCore(profile, folder);
            }
        }

        private static void WriteProfileCheckpointCore(Profile profile, string folder)
        {
            // Serialize before touching existing checkpoints.
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(profile, ProfileJsonContext.DefaultToUse.Profile));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "profile.json");
            string temporary = Path.Combine(folder, "profile.automation.tmp");
            string backup = Path.Combine(folder, "profile.automation.bak");
            Profile previous = TryReadProfile(file);
            Profile pending = TryReadProfile(temporary);
            string recoverySource = pending != null && (previous == null || CheckpointIsAtLeastAsRecent(temporary, file))
                ? temporary : previous != null ? file : null;
            if (recoverySource != null)
            {
                // Stage the backup separately so interruption cannot truncate
                // the only previous good checkpoint.
                string backupStage = backup + ".new";
                File.Copy(recoverySource, backupStage, true);
                using (var durableBackup = new FileStream(backupStage, FileMode.Open, FileAccess.ReadWrite))
                    durableBackup.Flush(true);
                if (TryReadProfile(backupStage) == null) throw new IOException("Profile backup validation failed");
                ReplaceCheckpoint(backupStage, backup);
            }
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            ReplaceCheckpoint(temporary, file);
        }

        private static void ReplaceCheckpoint(string source, string destination)
        {
            if (!File.Exists(destination)) File.Move(source, destination);
            else
            {
                try { File.Replace(source, destination, null); }
                catch (PlatformNotSupportedException) { CopyCheckpointDurably(source, destination); }
                catch (IOException)
                {
                    if (!File.Exists(source)) throw;
                    CopyCheckpointDurably(source, destination);
                }
            }
        }

        private static void CopyCheckpointDurably(string source, string destination)
        {
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write))
            {
                input.CopyTo(output);
                output.Flush(true);
            }
            // Keep the complete source until the fallback copy is durable.
            File.Delete(source);
        }

        private static string AutomationFingerprint(Profile profile)
        {
            string settings = JsonSerializer.Serialize(profile.AutoHunt, ProfileJsonContext.DefaultToUse.AutoHuntSettings);
            return settings + "|" + string.Join(",", profile.MobileQuickSlots ?? Array.Empty<int>())
                + "|" + profile.MobileQuickSlotsX + "|" + profile.MobileQuickSlotsY + "|" + profile.MobileAttackMode
                + "|" + profile.TopbarGumpPosition.X + "|" + profile.TopbarGumpPosition.Y
                + "|" + profile.TopbarGumpIsMinimized;
        }

        public static void SaveAutomationSettingsIfChanged(bool immediate = false)
        {
            lock (CheckpointLock)
            {
            Profile profile = CurrentProfile;
            string folder = ProfilePath;
            if (profile == null || string.IsNullOrEmpty(folder))
                return;

            long now = SaveClock.ElapsedMilliseconds;
            if (!immediate && now < _nextAutomationCheck)
                return;
            _nextAutomationCheck = now + 2000;

            try
            {
                string fingerprint = AutomationFingerprint(profile);
                if (string.Equals(fingerprint, _lastSavedAutomation, StringComparison.Ordinal))
                    return;
                WriteProfileCheckpointCore(profile, folder);
                _lastSavedAutomation = fingerprint;
            }
            catch (Exception ex)
            {
                // Do not mark the settings as saved. Retry on the next checkpoint.
                Log.Error("Automation profile save failed: " + ex.Message);
            }
            }
        }

        public static void UnLoadProfile()
        {
            lock (CheckpointLock)
            {
                CurrentProfile = null;
                ProfilePath = null;
                _lastSavedAutomation = null;
                _nextAutomationCheck = 0;
            }
        }
    }
}
