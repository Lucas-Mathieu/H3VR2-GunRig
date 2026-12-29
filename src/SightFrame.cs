// Where a gun's sight line is, in the gun's own space: a point on it level with the stock, looking down it. The
// calibration puts that point and direction at one place in the controller, so every gun's sights land on one line.
//   1. a mounted optic: its lens
//   2. measured iron sights (SightLines.cs)
//   3. the highest "front sight" part of the gun
//   4. a line a set height above the bore
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Footlong;
using Footlong.FirearmModules;
using UnityEngine;

namespace GunRig
{
    /// <summary>What the mod knows about one gun, kept with the object that aims it.</summary>
    internal sealed class Gun
    {
        const float LookEvery = 0.25f;      // seconds between searches for new parts

        static readonly ConditionalWeakTable<FirearmAiming, Gun> Known = new ConditionalWeakTable<FirearmAiming, Gun>();

        // By the main grip: a closed break action is aimed by its compound body, which is gone once the barrel splits
        // off. The grip is the same one before and after.
        sealed class Kept { internal Pose Frame; }
        static readonly ConditionalWeakTable<GrabPoint, Kept> KeptFrames = new ConditionalWeakTable<GrabPoint, Kept>();

        readonly FirearmAiming aiming;
        float lookAt = -1f;
        FirearmBase firearm;
        Transform lens;
        bool frontFound;
        readonly List<BoxCollider> fronts = new List<BoxCollider>();
        AdjustableStock[] adjustable = new AdjustableStock[0];
        FoldingStock[] folding = new FoldingStock[0];
        static readonly List<BoxCollider> Boxes = new List<BoxCollider>();

        internal string Model { get; private set; }
        internal bool IsPump { get; private set; }
        internal bool HasOptic => lens != null;

        // Pose bookkeeping of RigPatch.cs
        internal Pose Given, Final;         // after the rig, and after the game's later pose changes, in the last step
        internal bool HasGiven, HasFinal;
        internal Pose LastRig, HandOff;     // the last rig pose, and the offset kept while only the off hand holds
        internal bool HasLastRig, HasHandOff;
        internal Throwable.PoseModifier Recorder;

        Gun(FirearmAiming a) { aiming = a; }

        internal static Gun Of(FirearmAiming a)
        {
            var gun = Known.GetValue(a, x => new Gun(x));
            float now = Time.unscaledTime;
            if (now >= gun.lookAt || gun.firearm == null)
            {
                gun.lookAt = now + LookEvery;
                gun.Look();
            }
            return gun;
        }

        void Look()
        {
            var fb = GameAccess.FirearmOf(aiming);
            if (fb != firearm || Model == null)
            {
                firearm = fb;
                string name = fb != null ? fb.gameObject.name : "";
                int paren = name.IndexOf('(');
                Model = (paren >= 0 ? name.Substring(0, paren) : name).Trim();
                IsPump = Model.StartsWith("FA_PMP_", System.StringComparison.Ordinal);
                frontFound = false;
            }
            lens = FindLens();
            adjustable = aiming.GetComponentsInChildren<AdjustableStock>();
            folding = aiming.GetComponentsInChildren<FoldingStock>();
            if (!frontFound && fb != null)
            {
                frontFound = true;
                fronts.Clear();
                Boxes.Clear();
                aiming.GetComponentsInChildren(true, Boxes);
                foreach (var box in Boxes)
                    if (IsFrontSight(box.name)) fronts.Add(box);
            }
        }

        Transform FindLens()
        {
            var t = LensIn(aiming.gameObject);
            if (t != null) return t;
            var body = aiming.virtualRigidbody;
            var compound = body != null ? body.parent : null;
            if (compound != null)
                foreach (var child in compound.childBodies)
                    if (child != null && !child.transform.IsChildOf(aiming.transform))
                    {
                        t = LensIn(child.gameObject);
                        if (t != null) return t;
                    }
            return null;
        }

        static Transform LensIn(GameObject o)
        {
            foreach (var scope in o.GetComponentsInChildren<Scope>())
            {
                if (scope.lensRendererOcular != null) return scope.lensRendererOcular.transform;
                if (scope.lensRendererObjective != null) return scope.lensRendererObjective.transform;
            }
            foreach (var sight in o.GetComponentsInChildren<ReflexSight>())
            {
                var r = GameAccess.ReflexLens(sight);
                if (r != null) return r.transform;
            }
            return null;
        }

        static bool IsFrontSight(string name) =>
            name.Replace(" ", "").Replace("_", "").IndexOf("frontsight", System.StringComparison.OrdinalIgnoreCase) >= 0;

        Barrel FirstBarrel()
        {
            BarrelCollection barrels = null;
            switch (firearm)
            {
                case BreachLoadingFirearm b: barrels = b.barrels; break;
                case BoltActionFirearm b: barrels = b.barrels; break;
                case SelfLoadingFirearm s: barrels = GameAccess.SelfLoadingBarrels(s); break;
                case Revolver r: return GameAccess.RevolverBarrel(r);
            }
            return barrels != null && barrels.Count > 0 ? barrels[0] : null;
        }

        /// <summary>The break action is not shut: its hinge has swung, or its barrel is split off the gun's body.</summary>
        internal bool IsBrokenOpen()
        {
            if (!(firearm is BreachLoadingFirearm b) || b.breakActionHinge == null) return false;
            if (b.breakActionHinge.HingePosNrm > 0f) return true;
            var barrel = GameAccess.BarrelBody(b.breakActionHinge);
            var body = b.GetComponent<VirtualRigidbody>();
            if (barrel == null || body == null || barrel == body) return false;
            return barrel.parent == null || barrel.parent != body.parent;
        }

        /// <summary>The sight frame in the space of item, the body that is moved. False when the gun has none (no barrel, or a
        /// break action never seen shut).</summary>
        internal bool TryFrame(Transform item, GrabPoint main, out Pose frame)
        {
            frame = Pose.identity;
            if (firearm == null || !TryOwnFrame(firearm.transform, main, out Pose own)) return false;
            Quaternion turn = Quaternion.Inverse(item.rotation) * firearm.transform.rotation;
            frame = new Pose(item.InverseTransformPoint(firearm.transform.TransformPoint(own.position)), turn * own.rotation);
            return true;
        }

        // In the gun's own space. The body it is part of can have other axes.
        bool TryOwnFrame(Transform item, GrabPoint main, out Pose frame)
        {
            frame = Pose.identity;
            var barrel = FirstBarrel();
            if (barrel == null || barrel.muzzle == null) return false;

            // Open, the muzzle and front sight swing with the barrel. Aiming by them would turn the gun after the
            // barrel, which swings it again. The frame it had when shut is kept.
            if (IsBrokenOpen())
            {
                if (!KeptFrames.TryGetValue(main, out var kept)) return false;
                frame = kept.Frame;
                return true;
            }

            Vector3 muzzle = item.InverseTransformPoint(barrel.muzzle.position);
            Vector3 along = item.InverseTransformDirection(barrel.muzzle.forward);
            Vector3 on;
            if (lens != null)
            {
                on = item.InverseTransformPoint(lens.position);
                along = item.InverseTransformDirection(lens.forward);
            }
            else if (SightLines.TryGet(Model, out float height, out float slope))
            {
                on = new Vector3(0f, muzzle.y + height, muzzle.z);
                along.y += slope;
            }
            else if (TryFrontSight(item, out Vector3 tip))
                on = muzzle + Vector3.ProjectOnPlane(tip - muzzle, along);
            else
                on = new Vector3(0f, muzzle.y + SightLines.DefaultHeight, muzzle.z);

            along.Normalize();
            Vector3 stock = item.InverseTransformPoint(StockPoint(main));
            frame = new Pose(on + along * Vector3.Dot(stock - on, along), Quaternion.LookRotation(along, Vector3.up));
            KeptFrames.GetOrCreateValue(main).Frame = frame;
            return true;
        }

        bool TryFrontSight(Transform item, out Vector3 tip)
        {
            tip = default;
            float best = float.NegativeInfinity;
            foreach (var box in fronts)
            {
                if (box == null) continue;
                // A "front sight" child's pivot is the post's tip. The box also covers the ears around it.
                Transform post = null;
                foreach (Transform child in box.transform)
                    if (IsFrontSight(child.name)) { post = child; break; }
                Vector3 top = post != null ? post.position : box.transform.TransformPoint(box.center + new Vector3(0f, box.size.y * 0.5f, 0f));
                Vector3 p = item.InverseTransformPoint(top);
                if (p.y <= best) continue;
                best = p.y;
                tip = p;
            }
            return best > float.NegativeInfinity;
        }

        // The stock's point as if the stock was unfolded and pushed in, so neither changes where the sights are.
        Vector3 StockPoint(GrabPoint main)
        {
            var stock = GameAccess.FirstStock(aiming);
            if (stock == null) return main.transform.position;
            Vector3 p = stock.WorldStockPoint;
            Transform holder = stock.ReferenceTransform;
            foreach (var adj in adjustable)
            {
                Transform t = adj != null ? GameAccess.AdjTransform(adj) : null;
                if (t == null || !holder.IsChildOf(t)) continue;
                Vector3 local = t.InverseTransformPoint(p) - Quaternion.Inverse(t.localRotation) * (GameAccess.AdjAxis(adj) * GameAccess.AdjPos(adj));
                p = t.TransformPoint(local);
            }
            var foldingSight = stock.GetComponent<FoldingSight>();
            if (foldingSight != null && GameAccess.FoldingSightStart(foldingSight, stock.transform, out var start))
                p = Unturn(stock.transform, start, p);
            foreach (var fold in folding)
            {
                if (fold == null) continue;
                var extra = GameAccess.FoldExtra(fold);
                if (extra != null)
                    foreach (var part in extra)
                        if (part != null && part.transform != null && part.motionType == FireControlGroup.AnimationTransform.Motion.Rotation
                            && holder.IsChildOf(part.transform))
                            p = Unturn(part.transform, GameAccess.AnimStartRot(part), p);
                Transform t = GameAccess.FoldTransform(fold);
                if (t != null && holder.IsChildOf(t)) p = Unturn(t, GameAccess.FoldStartRot(fold), p);
            }
            return p;
        }

        // Where p, which turns with t, would be with t at its starting rotation.
        static Vector3 Unturn(Transform t, Quaternion start, Vector3 p) =>
            t.TransformPoint(Quaternion.Inverse(t.localRotation) * start * t.InverseTransformPoint(p));
    }
}
