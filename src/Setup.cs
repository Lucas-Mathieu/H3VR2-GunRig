// The calibration: with the gun in the trigger hand, the sticks turn and move it until its sights line up. The game does
// not see the sticks, the triggers, or A meanwhile. A label in front of the player says what each does.
using Footlong;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace GunRig
{
    internal static class Setup
    {
        const float DegreesPerSecond = 15f;
        const float MetresPerSecond = 0.05f;
        const float DeadZone = 0.15f;
        const float MaxAngle = 90f;
        const float MaxPlace = 1f;

        internal enum Step
        {
            Off,
            Release,    // started: waits until both triggers are let go
            Adjust,
            Done        // saved: waits until both triggers are let go
        }

        internal static Step State { get; private set; }
        internal static bool ForGun { get; private set; }
        static bool place;          // A: orientation or position
        static bool heldA;
        static TextMeshPro label;

        internal static void Apply(Harmony harmony) =>
            harmony.Patch(GameAccess.Method(typeof(Footlong.Input), "UpdateConsumableInputs"),
                prefix: new HarmonyMethod(typeof(Setup), nameof(BeforeConsumables)));

        internal static void Start(bool forGun)
        {
            Settings.RigOn.Value = true;
            if (forGun) Settings.PerGun.Value = true;
            ForGun = forGun;
            State = Step.Release;
            place = false;
            heldA = true;
        }

        /// <summary>Ends it without saving.</summary>
        internal static void Stop()
        {
            State = Step.Off;
            HideLabel();
        }

        /// <summary>The held gun can take its own correction now.</summary>
        static bool HasGun => Time.frameCount - RigPatch.HeldFrame < 10;
        static bool OpticBlocks => RigPatch.HeldOptic && Settings.PerGunSkipOptics.Value;

        static void BeforeConsumables(Footlong.Input __instance)
        {
            try
            {
                if (State == Step.Off) return;
                Run(__instance);
                Block(__instance);
                ShowLabel();
            }
            catch (System.Exception e)
            {
                Stop();
                Guard.Report("the calibration", e);
            }
        }

        static void Run(Footlong.Input i)
        {
            bool free = i.leftTrigger_raw < 0.2f && i.rightTrigger_raw < 0.2f;
            if (State != Step.Adjust)
            {
                if (free) State = State == Step.Release ? Step.Adjust : Step.Off;
                return;
            }
            if (i.leftTrigger_raw > 0.75f && i.rightTrigger_raw > 0.75f)
            {
                Settings.Save();
                State = Step.Done;
                return;
            }
            bool a = i.rightPrimaryButton_raw;
            if (a && !heldA) place = !place;
            heldA = a;
            if (ForGun && (!HasGun || OpticBlocks)) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var c = ForGun ? Settings.OwnOf(RigPatch.HeldModel) : Settings.Universal;
            Vector2 r = new Vector2(Shape(i.rightStick_raw.x), Shape(i.rightStick_raw.y));
            Vector2 l = new Vector2(Shape(i.leftStick_raw.x), Shape(i.leftStick_raw.y));
            if (place) c.Place = Clamp(c.Place + new Vector3(r.x, r.y, l.y) * (MetresPerSecond * dt), MaxPlace);
            else c.Angles = Clamp(c.Angles + new Vector3(-r.y, r.x, -l.x) * (DegreesPerSecond * dt), MaxAngle);
            if (ForGun) Settings.SetOwn(RigPatch.HeldModel, c);
            else Settings.Universal = c;
        }

        static float Shape(float v) => Mathf.Abs(v) < DeadZone ? 0f : v * Mathf.Abs(v);

        static Vector3 Clamp(Vector3 v, float max) =>
            new Vector3(Mathf.Clamp(v.x, -max, max), Mathf.Clamp(v.y, -max, max), Mathf.Clamp(v.z, -max, max));

        static void Block(Footlong.Input i)
        {
            i.leftStick_raw = i.rightStick_raw = i.leftStick = i.rightStick = Vector2.zero;
            i.leftTrigger_raw = i.rightTrigger_raw = i.leftTrigger = i.rightTrigger = 0f;
            i.rightPrimaryButton_raw = i.rightPrimaryButton = false;
        }

        internal static string Text()
        {
            if (State == Step.Done) return "Saved - release both triggers";
            if (ForGun && !HasGun) return "PER-GUN CALIBRATION\nGrab a gun with your trigger hand\nBoth triggers: exit";
            if (ForGun && OpticBlocks)
                return "PER-GUN CALIBRATION\nThis gun has an optic: it uses the\nuniversal calibration only\nBoth triggers: exit";
            return (ForGun ? "PER-GUN CALIBRATION: HELD GUN\n" : "UNIVERSAL CALIBRATION\nLine up the sights\n")
                + (place ? "POSITION\nR stick: right / up   L stick: fwd / back\nA: orientation   Both triggers: save"
                         : "ORIENTATION\nR stick: pitch / yaw   L stick: roll\nA: position   Both triggers: save");
        }

        static void ShowLabel()
        {
            if (State == Step.Off) { HideLabel(); return; }
            var cam = Camera.main;
            if (cam == null) return;
            if (label == null)
            {
                label = new GameObject("GunRig.Label").AddComponent<TextMeshPro>();
                label.fontSize = 0.22f;
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
            }
            string text = Text();
            if (label.text != text) label.text = text;
            Transform c = cam.transform;     // above the sights, where a shouldered gun does not hide it
            label.transform.SetPositionAndRotation(c.position + c.forward * 0.6f + c.up * 0.13f, c.rotation);
        }

        static void HideLabel()
        {
            if (label != null) Object.Destroy(label.gameObject);
            label = null;
        }

        internal static GameObject Label => label != null ? label.gameObject : null;
    }
}
