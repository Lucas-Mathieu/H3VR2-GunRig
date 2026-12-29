// Iron sight lines of the game's guns. The game has no iron sight data (only optics know where the eye goes), so these
// were measured on the guns and checked in the game: metres in the gun's own space, heights above the line of its
// muzzle: (rear z, rear height, front z, front height, muzzle z). Rear: inside an open notch, an aperture's centre, or
// the receiver or rib top of a bead shotgun. Front: the tip of the post, blade, or bead. Both ends are used, so the
// line's height and its slope against the bore are matched.
using System.Collections.Generic;

namespace GunRig
{
    internal static class SightLines
    {
        /// <summary>Metres above the bore, for a gun with no sight data at all.</summary>
        internal const float DefaultHeight = 0.045f;

        struct Line
        {
            internal float RearZ, RearY, FrontZ, FrontY, MuzzleZ;
        }

        static Line L(float rz, float ry, float fz, float fy, float mz) =>
            new Line { RearZ = rz, RearY = ry, FrontZ = fz, FrontY = fy, MuzzleZ = mz };

        static readonly Dictionary<string, Line> Irons = new Dictionary<string, Line>
        {
            ["FA_CLB_AKM"] = L(-0.033f, 0.04915f, 0.351f, 0.049f, 0.37f),
            ["FA_CLB_AK74"] = L(-0.033f, 0.04945f, 0.346f, 0.049f, 0.4189f),
            ["FA_CLB_AKMS"] = L(-0.033f, 0.04915f, 0.351f, 0.049f, 0.37f),
            ["FA_CLB_AKS74"] = L(-0.033f, 0.04945f, 0.346f, 0.049f, 0.4189f),
            ["FA_CLB_AKS74U"] = L(-0.0925f, 0.0528f, 0.139f, 0.053f, 0.2109f),
            ["FA_BLT_Mosin9130"] = L(0.152f, 0.0261f, 0.8f, 0.0258f, 0.816f),
            ["FA_OPB_SterlingMk4"] = L(-0.195f, 0.0285f, 0.205f, 0.0285f, 0.225f),
            ["FA_OPB_SterlingMk5"] = L(-0.195f, 0.0285f, 0.3375f, 0.0288f, 0.3961f),
            ["FA_CLB_VZ61Skorpion"] = L(0.025f, 0.0278f, 0.172f, 0.0287f, 0.2362f),
            ["FA_CLB_VZ68Skorpion"] = L(0.025f, 0.0278f, 0.175f, 0.0287f, 0.2362f),
            ["FA_CLB_R1022Classic"] = L(0.085f, 0.0201f, 0.47f, 0.0195f, 0.4818f),
            ["FA_CLB_R1022Tactical"] = L(0.055f, 0.0188f, 0.395f, 0.02f, 0.4412f),
            ["FA_BRL_ContenderG2_Rifle45_70"] = L(0.005f, 0.0205f, 0.51f, 0.0223f, 0.527f),
            ["FA_BRL_ContenderG2_Rifle223"] = L(0.005f, 0.0205f, 0.51f, 0.0223f, 0.527f),
            ["TempAssemblage_ContenderG2"] = L(0.005f, 0.0205f, 0.51f, 0.0223f, 0.527f),   // the certification range's G2
            ["FA_BRL_MartiniHenry"] = L(0.33f, 0.0200f, 0.895f, 0.021f, 0.9448f),
            ["FA_BRL_Trapdoor1884"] = L(-0.1206f, 0.0245f, 0.5196f, 0.02095f, 0.5601f),
            ["FA_BRL_RollingBlockCreedmoor"] = L(-0.025f, 0.0287f, 0.95f, 0.0224f, 0.9789f),
            ["FA_BRL_RollingBlockRifle_8x50"] = L(0.232f, 0.0161f, 0.813f, 0.016f, 0.8217f),
            ["FA_BRL_ThrowbackSingleShotgun_12Gauge"] = L(0.055f, 0.0145f, 0.745f, 0.0128f, 0.755f),
            ["FA_BRL_ThrowbackSingleShotgun_20Gauge"] = L(0.055f, 0.0145f, 0.745f, 0.0128f, 0.755f),
            ["FA_BRL_CoachGun12g_Full"] = L(-0.035f, 0.0144f, 0.458f, 0.0145f, 0.4729f),
            ["FA_BRL_CoachGun12g_Short"] = L(-0.035f, 0.0144f, 0.19f, 0.0136f, 0.1879f),
            ["FA_BRL_Cortari12Gauge"] = L(0.2f, 0.0182f, 0.834f, 0.0187f, 0.8374f),
            ["FA_CLB_SPAS12"] = L(0.264f, 0.0354f, 0.728f, 0.0346f, 0.7746f),
            ["FA_PMP_Model37_Riot"] = L(-0.07f, 0.0179f, 0.565f, 0.0128f, 0.5759f),
            ["FA_PMP_Model37_Extended"] = L(-0.07f, 0.0179f, 0.565f, 0.0128f, 0.5759f),
            ["FA_CLB_USAS12"] = L(-0.0161f, 0.0896f, 0.4442f, 0.0883f, 0.6327f),
        };

        // Guns that come without iron sights: a line just above their rail.
        static readonly Dictionary<string, float> BareRails = new Dictionary<string, float>
        {
            ["FA_BLT_M24A1"] = 0.0254f,
            ["FA_BLT_M24A2"] = 0.0354f,
            ["FA_CLB_CivAR15"] = 0.0325f,
            ["FA_CLB_P90_Tactical"] = 0.0975f,
            ["FA_CLB_S2000"] = 0.0357f,
        };

        /// <summary>The sight line's height above the muzzle at the muzzle, and its slope (up per forward).</summary>
        internal static bool TryGet(string model, out float height, out float slope)
        {
            slope = 0f;
            if (Irons.TryGetValue(model, out var l))
            {
                slope = (l.FrontY - l.RearY) / (l.FrontZ - l.RearZ);
                height = l.RearY + slope * (l.MuzzleZ - l.RearZ);
                return true;
            }
            return BareRails.TryGetValue(model, out height);
        }

        internal static bool HasIrons(string model) => Irons.ContainsKey(model);
    }
}
