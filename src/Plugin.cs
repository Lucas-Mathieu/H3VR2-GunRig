// Gun Rig for RETUBED: long guns for players with a physical gun stock ("gun rig").
//   Gun rig mode           the trigger hand alone places the gun, by its sight line. The off hand only holds on.
//   Disable virtual stock  the game no longer holds a shouldered gun at a set distance from the eye.
//
// Settings.cs     the settings, the calibration, and the page on the wrist menu
// GameAccess.cs   the game's private fields and methods the mod uses, all looked up in one place
// SightLines.cs   measured iron sight lines of the game's guns
// SightFrame.cs   where a gun's sight line is, in the gun's own space
// RigPatch.cs     the pose of a held gun (FirearmAiming)
// Setup.cs        the calibration mode: sticks, label
using BepInEx;
using TubeKit;

namespace GunRig
{
    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    [BepInDependency(TubeKitInfo.Guid, ModInfo.TubeKit)]
    public class Plugin : BaseUnityPlugin
    {
        internal static TubeMod Mod;
        internal static Feature Rig, SetupMode;

        void Awake()
        {
            Mod = TubeMod.Register(this);
            Settings.Bind(Config);
            // Each feature stands alone: one that does not fit a game build is off with a reason, the others work.
            Rig = Mod.TryPatch("Gun rig", RigPatch.Apply);
            SetupMode = Mod.TryPatch("Calibration", Setup.Apply);
            Settings.AddPage(Mod);
#if !RELEASE
            SelfTests.Add(Mod);
#endif
        }
    }

    /// <summary>Patch bodies run inside the game's own code: an error is written once per place and never thrown.</summary>
    internal static class Guard
    {
        static readonly System.Collections.Generic.HashSet<string> Said = new System.Collections.Generic.HashSet<string>();

        internal static int Count;

        internal static void Report(string where, System.Exception e)
        {
            Count++;
            if (Said.Add(where)) Plugin.Mod.Log.Error(where + " failed: " + e);
        }
    }
}
