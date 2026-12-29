// The game's private members the mod uses, looked up once by name. A missing one throws while the patch is applied, and
// TubeKit then turns that feature off with the reason.
using System;
using System.Collections.Generic;
using System.Reflection;
using Footlong;
using Footlong.FirearmModules;
using HarmonyLib;
using UnityEngine;

namespace GunRig
{
    internal static class GameAccess
    {
        // ---- FirearmAiming
        internal static AccessTools.FieldRef<FirearmAiming, FirearmAiming> Parent;
        internal static AccessTools.FieldRef<FirearmAiming, FirearmStock> ActiveStock;
        internal static AccessTools.FieldRef<FirearmAiming, float> StockBlend, TwoHandBlend, EaseIn;
        internal static AccessTools.FieldRef<FirearmAiming, bool> TwoHandAiming;
        internal static AccessTools.FieldRef<FirearmAiming, int> HandsHolding;
        internal static AccessTools.FieldRef<FirearmAiming, InteractionHand> HeldHand0, EaseHand;
        internal static AccessTools.FieldRef<FirearmAiming, Grip> HeldGrip0;
        internal static AccessTools.FieldRef<FirearmAiming, Interactable> EaseInteractable;
        internal static AccessTools.FieldRef<FirearmAiming, GrabPoint> EaseGrabPoint;
        internal delegate void VirtualStockCall(FirearmAiming self, Vector3 pos, Quaternion rot, Transform item, out Vector3 stocked, bool blend);
        internal static VirtualStockCall VirtualStock;

        // ---- hands, break actions, sights
        internal static AccessTools.FieldRef<HandAnimator, float> HandBlend;
        internal static Action<HandAnimator> HandLateUpdate;
        internal static AccessTools.FieldRef<BreakActionHingePhysical, VirtualRigidbody> BarrelBody;
        internal static AccessTools.FieldRef<ReflexSight, MeshRenderer> ReflexLens;

        // ---- stocks
        internal static AccessTools.FieldRef<AdjustableStock, Transform> AdjTransform;
        internal static AccessTools.FieldRef<AdjustableStock, Vector3> AdjAxis;
        internal static AccessTools.FieldRef<AdjustableStock, float> AdjPos;
        internal static AccessTools.FieldRef<FoldingStock, Transform> FoldTransform;
        internal static AccessTools.FieldRef<FoldingStock, Quaternion> FoldStartRot;
        internal static AccessTools.FieldRef<FoldingStock, FireControlGroup.AnimationTransform[]> FoldExtra;
        internal static AccessTools.FieldRef<FireControlGroup.AnimationTransform, Quaternion> AnimStartRot;
        internal static AccessTools.FieldRef<SelfLoadingFirearm, BarrelCollection> SelfLoadingBarrels;
        internal static AccessTools.FieldRef<Revolver, Barrel> RevolverBarrel;
        static FieldInfo foldingSightParts, partTransform, partRotates, partStartRot;

        internal static void InitRig()
        {
            Parent = F<FirearmAiming, FirearmAiming>("_parent");
            ActiveStock = F<FirearmAiming, FirearmStock>("_activeStock");
            StockBlend = F<FirearmAiming, float>("_stockBlend");
            TwoHandBlend = F<FirearmAiming, float>("_twoHandBlend");
            EaseIn = F<FirearmAiming, float>("_easeIn");
            TwoHandAiming = F<FirearmAiming, bool>("_twoHandAiming");
            HandsHolding = F<FirearmAiming, int>("_handsHolding");
            HeldHand0 = F<FirearmAiming, InteractionHand>("_heldHand0");
            HeldGrip0 = F<FirearmAiming, Grip>("_heldGrip0");
            EaseHand = F<FirearmAiming, InteractionHand>("_easeInHand");
            EaseInteractable = F<FirearmAiming, Interactable>("_easeInInteractable");
            EaseGrabPoint = F<FirearmAiming, GrabPoint>("_easeInGrabPoint");
            VirtualStock = AccessTools.MethodDelegate<VirtualStockCall>(Method(typeof(FirearmAiming), "VirtualStock"));

            HandBlend = F<HandAnimator, float>("smoothFromPoseBlend");
            HandLateUpdate = AccessTools.MethodDelegate<Action<HandAnimator>>(Method(typeof(HandAnimator), "LateUpdate"));
            BarrelBody = F<BreakActionHingePhysical, VirtualRigidbody>("_barrelBody");
            ReflexLens = F<ReflexSight, MeshRenderer>("_lensRenderer");
            SelfLoadingBarrels = F<SelfLoadingFirearm, BarrelCollection>("barrels");
            RevolverBarrel = F<Revolver, Barrel>("barrel");

            AdjTransform = F<AdjustableStock, Transform>("_stockTransform");
            AdjAxis = F<AdjustableStock, Vector3>("_stockAxis");
            AdjPos = F<AdjustableStock, float>("_stockPos");
            FoldTransform = F<FoldingStock, Transform>("_stockTransform");
            FoldStartRot = F<FoldingStock, Quaternion>("_stockStartRot");
            FoldExtra = F<FoldingStock, FireControlGroup.AnimationTransform[]>("_additionalAnimation");
            AnimStartRot = F<FireControlGroup.AnimationTransform, Quaternion>("startRot");
            foldingSightParts = Field(typeof(FoldingSight), "transforms");
            Type part = foldingSightParts.FieldType.GetElementType();
            partTransform = Field(part, "transform");
            partRotates = Field(part, "movementIsRotational");
            partStartRot = Field(part, "startRot");
        }

        /// <summary>The rotation a folding sight's part starts with, when it turns this transform.</summary>
        internal static bool FoldingSightStart(FoldingSight sight, Transform t, out Quaternion start)
        {
            if (foldingSightParts.GetValue(sight) is Array parts)
                foreach (object part in parts)
                    if (part != null && (bool)partRotates.GetValue(part) && (Transform)partTransform.GetValue(part) == t)
                    {
                        start = (Quaternion)partStartRot.GetValue(part);
                        return true;
                    }
            start = Quaternion.identity;
            return false;
        }

        internal static MethodInfo Method(Type type, string name) =>
            AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);

        internal static FieldInfo Field(Type type, string name) =>
            AccessTools.DeclaredField(type, name) ?? throw new MissingFieldException(type.Name, name);

        internal static AccessTools.FieldRef<T, V> F<T, V>(string name) where T : class
        {
            Field(typeof(T), name);
            return AccessTools.FieldRefAccess<T, V>(name);
        }

        // ---- small lookups

        internal static FirearmBase FirearmOf(Component c)
        {
            var fb = c.GetComponent<FirearmBase>();
            return fb != null ? fb : c.GetComponentInChildren<FirearmBase>(true);
        }

        internal static GrabPoint MainGrip(FirearmAiming a) => MainGrip(a.builtInGrips) ?? MainGrip(a.AttachedGrips);

        static GrabPoint MainGrip(List<Grip> grips)
        {
            for (int i = 0; i < grips.Count; i++)
                if (grips[i] != null && grips[i].IsMainGrip && grips[i].grabPoint != null) return grips[i].grabPoint;
            return null;
        }

        internal static FirearmStock FirstStock(FirearmAiming a) => FirstStock(a.builtInStocks) ?? FirstStock(a.AttachedStocks);

        static FirearmStock FirstStock(List<FirearmStock> stocks)
        {
            for (int i = 0; i < stocks.Count; i++)
                if (stocks[i] != null) return stocks[i];
            return null;
        }
    }
}
