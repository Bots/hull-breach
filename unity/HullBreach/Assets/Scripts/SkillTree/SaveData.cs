using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HullBreach.SkillTree
{
    /// <summary>
    /// MVP_PLAN Phase 6.2. The crew's salvage and unlocked nodes, as a JSON file
    /// in persistentDataPath. One pool per machine: there is no roster yet, and
    /// every player on a dive gets the same payout, so the pools stay in step
    /// for a friend group that always plays together.
    ///
    /// Tests point it elsewhere with <see cref="PathOverride"/> or the
    /// <c>-hbsave &lt;file&gt;</c> command-line argument so they never touch a
    /// real save.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int Version = 1;
        public int Salvage;
        public int LifetimeSalvage;
        public int DivesCompleted;
        public List<string> Unlocked = new();

        /// <summary>Set by tests. Wins over -hbsave and the default location.</summary>
        public static string PathOverride;

        /// <summary>Fired after anything changes and is written to disk.</summary>
        public static event Action Changed;

        private static SaveData _current;
        private static string _loadedFrom;

        public static string FilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(PathOverride))
                {
                    return PathOverride;
                }

                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "-hbsave")
                    {
                        return args[i + 1];
                    }
                }

                return Path.Combine(Application.persistentDataPath, "hullbreach_save.json");
            }
        }

        /// <summary>The live save. Reloads by itself if the path changed (a test swapped it).</summary>
        public static SaveData Current
        {
            get
            {
                string path = FilePath;
                if (_current == null || _loadedFrom != path)
                {
                    _current = Load(path);
                    _loadedFrom = path;
                }
                return _current;
            }
        }

        public bool IsUnlocked(string id) => Unlocked.Contains(id);

        public static SaveData Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                    if (data != null)
                    {
                        data.Unlocked ??= new List<string>();
                        return data;
                    }
                }
            }
            catch (Exception e)
            {
                // A broken save shouldn't stop the game from starting. Keep the bad
                // file next to the new one so nothing is silently thrown away.
                Debug.LogError($"[SaveData] Couldn't read {path}: {e.Message}. Starting fresh, old file kept as .bad");
                try { File.Copy(path, path + ".bad", true); } catch { }
            }
            return new SaveData();
        }

        /// <summary>Writes the current save to disk (via a temp file, so a crash mid-write can't corrupt it).</summary>
        public static void Save()
        {
            string path = FilePath;
            SaveData data = Current;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tmp, path);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveData] Couldn't write {path}: {e.Message}");
            }
            Changed?.Invoke();
        }

        /// <summary>Drops the cached copy so the next access re-reads the file. Tests use this.</summary>
        public static void Reload()
        {
            _current = null;
            _loadedFrom = null;
        }
    }
}
