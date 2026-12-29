// The settings, the calibration, and the page (on the wrist menu's RETUBED tab and in the VendO's ConfiguR).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using TubeKit;
using UnityEngine;

namespace GunRig
{
    /// <summary>Where the sight line sits in the trigger hand's controller: an angle, and a place along the turned axes.</summary>
    internal struct Calibration
    {
        internal Vector3 Angles;    // pitch, yaw, roll in degrees
        internal Vector3 Place;     // right, up, forward in metres

        internal static readonly Calibration Default = new Calibration { Place = new Vector3(0f, 0.08f, -0.30f) };

        internal bool IsZero => Angles == Vector3.zero && Place == Vector3.zero;

        public static Calibration operator +(Calibration a, Calibration b) =>
            new Calibration { Angles = a.Angles + b.Angles, Place = a.Place + b.Place };
    }

    internal static class Settings
    {
        internal static ConfigEntry<bool> NoVirtualStock, RigOn, ExcludePumps, PerGun, PerGunSkipOptics;
        static ConfigEntry<float> pitch, yaw, roll, right, up, forward;
        static ConfigEntry<string> perGunValues;
        static ConfigEntry<bool> imported;

        internal static SettingsPage Page;
        internal static SettingsRow UniversalButton, PerGunButton;

        /// <summary>The calibration for every gun. Setup changes it in memory and saves it once, at the end.</summary>
        internal static Calibration Universal;

        static readonly Dictionary<string, Calibration> Guns = new Dictionary<string, Calibration>();
        static bool writing;

        internal static void Bind(ConfigFile config)
        {
            RigOn = config.Bind("General", "GunRigMode", true,
                "The hand on the main grip alone places a gun that has a stock, by its sight line. The other hand only holds on.");
            NoVirtualStock = config.Bind("General", "DisableVirtualStock", true,
                "The game does not hold a shouldered gun at a set distance from your eye. Recoil stays as for a shouldered gun.");
            ExcludePumps = config.Bind("General", "ExcludePumpShotguns", true,
                "Pump-action shotguns keep the game's own two-handed aiming and virtual stock.");
            PerGun = config.Bind("Calibration", "PerGunCalibration", false,
                "Each gun can have its own correction on top of the universal calibration.");
            PerGunSkipOptics = config.Bind("Calibration", "PerGunSkipOptics", true,
                "A gun with an optic on it uses the universal calibration only.");
            pitch = config.Bind("Calibration", "Pitch", Calibration.Default.Angles.x, "Degrees.");
            yaw = config.Bind("Calibration", "Yaw", Calibration.Default.Angles.y, "Degrees.");
            roll = config.Bind("Calibration", "Roll", Calibration.Default.Angles.z, "Degrees.");
            right = config.Bind("Calibration", "Right", Calibration.Default.Place.x, "Metres.");
            up = config.Bind("Calibration", "Up", Calibration.Default.Place.y, "Metres.");
            forward = config.Bind("Calibration", "Forward", Calibration.Default.Place.z, "Metres.");
            perGunValues = config.Bind("Calibration", "PerGunValues", "",
                "The guns' own corrections, written by the calibration: name=pitch,yaw,roll,right,up,forward;...");
            imported = config.Bind("Calibration", "ImportChecked", false,
                "Set once the mod has looked for a calibration made with the headset version of Gun Rig.");

            if (!imported.Value)
            {
                try { ImportFromSave(); }
                catch (Exception e) { Plugin.Mod.Log.Warning("No calibration was taken from the save: " + e.Message); }
                imported.Value = true;
            }
            Read();
            foreach (var entry in new ConfigEntryBase[] { pitch, yaw, roll, right, up, forward, perGunValues })
                if (entry is ConfigEntry<float> f) f.SettingChanged += OnEdited;
                else ((ConfigEntry<string>)entry).SettingChanged += OnEdited;
        }

        // Changed outside the calibration, on the Mods page.
        static void OnEdited(object sender, EventArgs e)
        {
            if (!writing) Read();
        }

        static void Read()
        {
            Universal = new Calibration
            {
                Angles = new Vector3(pitch.Value, yaw.Value, roll.Value),
                Place = new Vector3(right.Value, up.Value, forward.Value),
            };
            Guns.Clear();
            foreach (string part in perGunValues.Value.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq < 1) continue;
                string[] v = part.Substring(eq + 1).Split(',');
                var n = new float[6];
                bool ok = v.Length == 6;
                for (int i = 0; ok && i < 6; i++) ok = Parse(v[i], out n[i]);
                if (ok) Guns[part.Substring(0, eq).Trim()] = new Calibration { Angles = new Vector3(n[0], n[1], n[2]), Place = new Vector3(n[3], n[4], n[5]) };
            }
        }

        static bool Parse(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Writes the calibration to the config file.</summary>
        internal static void Save()
        {
            var file = pitch.ConfigFile;
            bool each = file.SaveOnConfigSet;
            writing = true;
            file.SaveOnConfigSet = false;
            try
            {
                pitch.Value = Universal.Angles.x;
                yaw.Value = Universal.Angles.y;
                roll.Value = Universal.Angles.z;
                right.Value = Universal.Place.x;
                up.Value = Universal.Place.y;
                forward.Value = Universal.Place.z;
                var parts = new List<string>();
                foreach (var g in Guns)
                    if (!g.Value.IsZero)
                        parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1:R},{2:R},{3:R},{4:R},{5:R},{6:R}", g.Key,
                            g.Value.Angles.x, g.Value.Angles.y, g.Value.Angles.z, g.Value.Place.x, g.Value.Place.y, g.Value.Place.z));
                perGunValues.Value = string.Join(";", parts);
            }
            finally
            {
                file.SaveOnConfigSet = each;
                writing = false;
            }
            if (each) file.Save();
        }

        internal static Calibration OwnOf(string model) =>
            model != null && Guns.TryGetValue(model, out var c) ? c : default;

        internal static void SetOwn(string model, Calibration c) => Guns[model] = c;

        internal static Calibration For(string model, bool optic) =>
            PerGun.Value && !(optic && PerGunSkipOptics.Value) ? Universal + OwnOf(model) : Universal;

        // The headset version of this mod kept its calibration in the game's settings, and RETUBED brings the headset's
        // save over. It is read once, on the first start, and the save is never written.
        static void ImportFromSave()
        {
            string saves = Path.Combine(Footlong.PortCompat.RecompPaths.PersistentDataPath, "SaveData");
            if (!Directory.Exists(saves)) return;
            string[] profiles = Directory.GetDirectories(saves, "Profile*");
            Array.Sort(profiles, StringComparer.Ordinal);
            foreach (string profile in profiles)
            {
                string path = Path.Combine(profile, "footlong.base", "Settings.json.gz");
                if (!File.Exists(path)) continue;
                string text;
                using (var file = File.OpenRead(path))
                using (var zip = new GZipStream(file, CompressionMode.Decompress))
                using (var reader = new StreamReader(zip))
                    text = reader.ReadToEnd();
                var entries = new[] { pitch, yaw, roll, right, up, forward };
                var keys = new[] { "pitch", "yaw", "roll", "x", "y", "z" };
                var found = new float[6];
                bool all = true;
                for (int i = 0; i < 6 && all; i++)
                {
                    var m = Regex.Match(text, "\"gunrig\\.sight\\." + keys[i] + "\"\\s*:\\s*(-?[0-9.eE+-]+)");
                    all = m.Success && Parse(m.Groups[1].Value, out found[i]);
                }
                if (!all) continue;
                for (int i = 0; i < 6; i++) entries[i].Value = found[i];
                Take(text, "enabled", RigOn);
                Take(text, "noVirtualStock", NoVirtualStock);
                Take(text, "excludePump", ExcludePumps);
                Take(text, "perGunSkipOptic", PerGunSkipOptics);
                Plugin.Mod.Log.Info("Your calibration and settings from the headset version of Gun Rig were taken over.");
                return;
            }
        }

        static void Take(string save, string key, ConfigEntry<bool> entry)
        {
            var m = Regex.Match(save, "\"gunrig\\." + key + "\"\\s*:\\s*(true|false)");
            if (m.Success) entry.Value = m.Groups[1].Value == "true";
        }

        internal static void AddPage(TubeMod mod)
        {
            Page = mod.Settings.AddPage("Gun Rig", new SettingsPageOptions { OnConfiguR = true });
            Func<bool> rig = () => Plugin.Rig.IsAvailable;
            Func<bool> setup = () => Plugin.Rig.IsAvailable && Plugin.SetupMode.IsAvailable;
            Page.Toggle(RigOn, "Gun rig mode").EnabledWhen = rig;
            Page.Toggle(NoVirtualStock, "Disable virtual stock").EnabledWhen = rig;
            Page.Toggle(ExcludePumps, "Exclude pump shotguns").EnabledWhen = rig;
            UniversalButton = Page.Button("Set up universal calibration", () => Setup.Start(false));
            UniversalButton.ShownWhen = () => !PerGun.Value;
            UniversalButton.EnabledWhen = setup;
            PerGunButton = Page.Button("Calibrate held gun", () => Setup.Start(true));
            PerGunButton.ShownWhen = () => PerGun.Value;
            PerGunButton.EnabledWhen = setup;
            Page.Toggle(PerGun, "Per-gun calibration").EnabledWhen = rig;
            Page.Toggle(PerGunSkipOptics, "Per-gun: skip with optics").EnabledWhen = rig;
            if (!rig() || !setup()) Page.Label("Not available on this game build.");
        }
    }
}
