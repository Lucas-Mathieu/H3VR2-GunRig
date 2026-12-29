// The pose of a held gun. FirearmAiming.ApplyAiming works out where the hands want the gun, once per physics step.
//   before it   while the trigger hand holds the main grip, two-handed aiming stays off. No ease-in into the hand
//   after it    the gun's sight line goes to its calibrated place in the trigger hand's controller, and the stock's own
//               shoulder test runs on that pose, so the recoil still knows when the gun is shouldered
// FirearmAiming.LateUpdate: physics moves the gun only at its own rate, so between steps the gun would lag the hand and
// shake in the sights. Before each picture the gun is put where physics is pulling it.
// Only guns with a stock are touched. A pistol never is.
using Footlong;
using HarmonyLib;
using UnityEngine;

namespace GunRig
{
    internal static class RigPatch
    {
        const float SnapDistance = 0.15f;   // metres and degrees: farther off, something is in the gun's way
        const float SnapAngle = 10f;

        /// <summary>The gun the trigger hand holds in gun rig mode, for the calibration.</summary>
        internal static string HeldModel { get; private set; }
        internal static bool HeldOptic { get; private set; }
        internal static int HeldFrame { get; private set; } = -10;

        internal static void Apply(Harmony harmony)
        {
            GameAccess.InitRig();
            harmony.Patch(GameAccess.Method(typeof(FirearmAiming), "ApplyAiming"),
                prefix: new HarmonyMethod(typeof(RigPatch), nameof(BeforeAiming)),
                postfix: new HarmonyMethod(typeof(RigPatch), nameof(AfterAiming)));
            harmony.Patch(GameAccess.Method(typeof(FirearmAiming), "Awake"), postfix: new HarmonyMethod(typeof(RigPatch), nameof(AfterAwake)));
            harmony.Patch(GameAccess.Method(typeof(FirearmAiming), "OnDestroy"), postfix: new HarmonyMethod(typeof(RigPatch), nameof(AfterDestroy)));
            harmony.Patch(GameAccess.Method(typeof(FirearmAiming), "LateUpdate"), postfix: new HarmonyMethod(typeof(RigPatch), nameof(AfterLateUpdate)));
        }

        static bool Excluded(Gun gun) => gun.IsPump && Settings.ExcludePumps.Value;

        internal static bool IsRig(FirearmAiming a) =>
            Settings.RigOn.Value && GameAccess.FirstStock(a) != null && !Excluded(Gun.Of(a));

        // An attachment's own aiming, or a call for a body that is not the gun's root: the game does nothing there.
        static bool Aims(FirearmAiming a, Interactable item) => GameAccess.Parent(a) == null && item == a.interactable.Root;

        // ---- the recorder: the pose after every pose change of the step (recoil, a break action's shift)

        static void AfterAwake(FirearmAiming __instance)
        {
            try
            {
                var a = __instance;
                var gun = Gun.Of(a);
                Throwable.ModifyPose record = (Interactable item, ref Vector3 pos, ref Quaternion rot) =>
                {
                    if (!gun.HasGiven) return;
                    gun.Final = new Pose(pos, rot);
                    gun.HasFinal = true;
                };
                gun.Recorder = new Throwable.PoseModifier(record, int.MaxValue, false);
                a.throwable.AddTargetPoseMod(gun.Recorder);
            }
            catch (System.Exception e) { Guard.Report("the pose recorder", e); }
        }

        static void AfterDestroy(FirearmAiming __instance)
        {
            try
            {
                var gun = Gun.Of(__instance);
                if (gun.Recorder != null && __instance.throwable != null) __instance.throwable.RemoveTargetPoseMod(gun.Recorder);
                gun.Recorder = null;
            }
            catch (System.Exception e) { Guard.Report("removing the pose recorder", e); }
        }

        // ---- the physics step

        static void BeforeAiming(FirearmAiming __instance, Interactable __0)
        {
            try
            {
                var a = __instance;
                if (!Aims(a, __0) || !IsRig(a)) return;
                var main = GameAccess.MainGrip(a);
                if (main == null) return;
                // Handed over to the off hand, the gun must not ease into the game's one-handed hold either.
                if (main.IsBeingHeld) GameAccess.TwoHandAiming(a) = false;
                else if (!Gun.Of(a).HasLastRig) return;
                var hand = GameAccess.HeldHand0(a);
                var grip = GameAccess.HeldGrip0(a);
                if (hand == null || grip == null) return;
                GameAccess.EaseHand(a) = hand;
                GameAccess.EaseGrabPoint(a) = grip.grabPoint;
                GameAccess.EaseInteractable(a) = __0;
                GameAccess.EaseIn(a) = 1f;
            }
            catch (System.Exception e) { Guard.Report("before aiming", e); }
        }

        static void AfterAiming(FirearmAiming __instance, Interactable __0, ref Vector3 __1, ref Quaternion __2)
        {
            try
            {
                var a = __instance;
                if (!Aims(a, __0)) return;
                var gun = Gun.Of(a);
                gun.HasGiven = gun.HasFinal = false;
                var stock = GameAccess.FirstStock(a);
                if (stock == null || Excluded(gun)) return;
                bool rig = Settings.RigOn.Value;
                if (rig)
                {
                    var main = GameAccess.MainGrip(a);
                    if (main != null)
                    {
                        var pose = new Pose(__1, __2);
                        if (main.IsBeingHeld)
                        {
                            if (TryRigPose(a, gun, __0, main, out var placed)) pose = placed;
                            gun.LastRig = pose;
                            gun.HasLastRig = true;
                            gun.HasHandOff = false;
                        }
                        else HandOff(a, gun, ref pose);
                        __1 = pose.position;
                        __2 = pose.rotation;
                    }
                }
                bool noStock = Settings.NoVirtualStock.Value;
                if (rig || noStock)
                {
                    // Only the shoulder test's result (the stock blend) is wanted. The place it gives is dropped.
                    if (GameAccess.ActiveStock(a) == null) GameAccess.ActiveStock(a) = stock;
                    GameAccess.VirtualStock(a, __1, __2, __0.transform, out _, true);
                }
                gun.Given = new Pose(__1, __2);
                gun.HasGiven = true;
                if (noStock) GameAccess.ActiveStock(a) = null;
            }
            catch (System.Exception e) { Guard.Report("aiming", e); }
        }

        // The trigger hand let go while the off hand still holds: the gun stays as it was in that hand, not jumping to the
        // game's one-handed hold, until it is let go or the trigger hand is back.
        static void HandOff(FirearmAiming a, Gun gun, ref Pose pose)
        {
            if (GameAccess.HandsHolding(a) == 0) { gun.HasLastRig = gun.HasHandOff = false; return; }
            if (!gun.HasLastRig) return;
            if (!gun.HasHandOff)
            {
                gun.HandOff = Relative(pose, gun.LastRig);
                gun.HasHandOff = true;
            }
            pose = Combine(pose, gun.HandOff);
        }

        static bool TryRigPose(FirearmAiming a, Gun gun, Interactable item, GrabPoint main, out Pose pose)
        {
            pose = default;
            HeldModel = gun.Model;
            HeldOptic = gun.HasOptic;
            HeldFrame = Time.frameCount;
            if (GameAccess.TwoHandBlend(a) != 0f) return false;
            Transform hand = main.MainHoldingHand.controller;
            if (hand == null || !gun.TryFrame(item.transform, main, out Pose sight)) return false;
            var c = Settings.For(gun.Model, gun.HasOptic);
            Quaternion aim = hand.rotation * Quaternion.Euler(c.Angles);
            Quaternion rot = aim * Quaternion.Inverse(sight.rotation);
            pose = new Pose(hand.position + aim * c.Place - rot * sight.position, rot);
            return true;
        }

        // ---- the picture

        static void AfterLateUpdate(FirearmAiming __instance)
        {
            try
            {
                var a = __instance;
                if (GameAccess.Parent(a) != null || Pause.IsPaused || GameAccess.HandsHolding(a) == 0) return;
                var item = a.interactable;
                if (item == null || item.Root != item) return;
                if (!IsRig(a)) return;
                var main = GameAccess.MainGrip(a);
                if (main == null || !main.IsBeingHeld) return;
                var gun = Gun.Of(a);
                // Open, every move of the gun pulls at the hinge. Physics brings it to the same pose.
                if (gun.IsBrokenOpen() || !TryRigPose(a, gun, item, main, out Pose target)) return;
                Rigidbody body = item.Rigidbody;
                if (body == null || HoldsJoint(item, body)) return;
                if (gun.HasFinal) target = Combine(target, Relative(gun.Given, gun.Final));

                Transform t = item.transform;
                Vector3 from = t.position;
                if (!((target.position - from).magnitude < SnapDistance) || !(Quaternion.Angle(target.rotation, t.rotation) < SnapAngle)) return;
                Quaternion turn = target.rotation * Quaternion.Inverse(t.rotation);
                Move(body.transform, turn, from, target.position);
                var own = item.virtualRigidbody;
                if (own != null)
                    foreach (var joint in own.jointedBodies)
                        if (joint != null && joint.Rigidbody != null && joint.Rigidbody != body)
                            Move(joint.Rigidbody.transform, turn, from, target.position);
                Redraw(Footlong.Input.XRHand.Right);
                Redraw(Footlong.Input.XRHand.Left);
            }
            catch (System.Exception e) { Guard.Report("the picture", e); }
        }

        static void Move(Transform t, Quaternion turn, Vector3 from, Vector3 to) =>
            t.SetPositionAndRotation(to + turn * (t.position - from), turn * t.rotation);

        // A hand holds a part that hangs on the gun by a joint: that hand moves it.
        static bool HoldsJoint(Interactable item, Rigidbody body)
        {
            var own = item.virtualRigidbody;
            if (own == null) return false;
            foreach (var joint in own.jointedBodies)
                if (joint != null && joint.Rigidbody != null && joint.Rigidbody != body && joint.interactable != null && joint.interactable.IsBeingHeld)
                    return true;
            return false;
        }

        // The hands may already be posed for this picture, on the gun's old place.
        static void Redraw(Footlong.Input.XRHand which)
        {
            var hand = Singleton<Player>.I.GetInteractionHand(which);
            if (hand == null || hand.HoldingInteractable == null || hand.animator == null) return;
            float blend = GameAccess.HandBlend(hand.animator);
            GameAccess.HandLateUpdate(hand.animator);
            GameAccess.HandBlend(hand.animator) = blend;
        }

        static Pose Relative(Pose from, Pose to)
        {
            Quaternion inverse = Quaternion.Inverse(from.rotation);
            return new Pose(inverse * (to.position - from.position), inverse * to.rotation);
        }

        static Pose Combine(Pose a, Pose b) => new Pose(a.position + a.rotation * b.position, a.rotation * b.rotation);
    }
}
