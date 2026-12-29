// The mod's desktop self-test: test.cmd, or tubekit.py test --suite main. Left out of the players' build.
// Suite "main" holds every gun of the game in the player's right hand, with its hammer cocked:
//   long guns   the sight line sits at its calibrated place, the off hand cannot move it, a folded stock does not move it,
//               a break action opens without turning the gun, and a picture along the line shows the sights
//   the rest    pistols and excluded pump shotguns are held as without the mod, to a tenth of a millimetre
// Then the recoil's shoulder test, a shot, the calibration with the sticks, and the settings page.
using System.Collections;
using System.Collections.Generic;
using Footlong;
using Footlong.Serialization;
using TubeKit;
using UnityEngine;
using XRHand = Footlong.Input.XRHand;

namespace GunRig
{
    internal static class SelfTests
    {
        static readonly string[] Guns =
        {
            "AK74", "AKM", "AKMS", "AKS74", "AKS74U", "CivFlattopAR15", "M4A1", "S2000", "SCARH", "SCARH_CQC", "SCARL", "SCARL_CQC",
            "P90_Tactical", "P90_USG", "R1022Classic", "R1022Tactical", "SPAS12", "USAS12", "SterlingMk4", "SterlingMk5", "SterlingMk7",
            "Vz61Skorpion", "Vz68Skorpion", "M24A1", "M24A2", "Mosin9130", "Model37", "Model37_Extended", "Model37_Stakeout",
            "ContenderG2", "ContenderG2_223", "MartiniHenry", "Trapdoor1884", "RollingBlockCreedmoor", "RollingBlockRifle8x50",
            "ThrowbackSingleShotgun_12Gauge", "ThrowbackSingleShotgun_20Gauge", "CoachGun12g", "CoachGun12g_Full", "CoachGun12g_SawedOff",
            "CortariShotgun_12Gauge",
            "G17Gen3", "HPoint380", "M1911A1", "PPC", "ContenderG2_22LR", "PythonRevolver", "RollingBlock1867Pistol", "NagantM1877",
        };

        internal static void Add(TubeMod mod)
        {
            mod.SelfTest.Suite("main", run => new Test(run).Run(Guns), new SelfTestOptions { TimeLimitSeconds = 1800 });
            mod.SelfTest.Suite("open", run => new Test(run) { trace = true }.Run(new[] { "CoachGun12g", "CortariShotgun_12Gauge", "ContenderG2", "ThrowbackSingleShotgun_12Gauge", "CoachGun12g_Full", "CoachGun12g" }), new SelfTestOptions { TimeLimitSeconds = 900 });
            // Needs TubeKit's developer build: tubekit.py test --suite wrist --tubekit <TubeKit.dll>
            mod.SelfTest.Suite("wrist", run => new Test(run).Wrist(), new SelfTestOptions { TimeLimitSeconds = 900 });
            mod.SelfTest.Suite("quick", run => new Test(run).Run(new[] { "AKM", "Trapdoor1884", "CoachGun12g" }), new SelfTestOptions { TimeLimitSeconds = 900 });
        }

        sealed class Test
        {
            readonly SelfTestRun run;
            TestHands hands;
            Pose line;      // where every sight line has to be: level with the shoulder, through the eye
            GameObject item;
            FirearmAiming aim;
            Interactable root;
            GrabPoint main;
            internal bool trace;
            readonly List<string> table = new List<string>();

            internal Test(SelfTestRun r) { run = r; }

            internal IEnumerator Run(string[] guns)
            {
                run.Stage("wait for the Hub", 900);
                yield return run.WaitForHub();
                yield return run.WaitSettled();
                run.Check("the patches are in place", Plugin.Rig.IsAvailable && Plugin.SetupMode.IsAvailable, Plugin.Rig + ", " + Plugin.SetupMode);
                run.Log($"calibration: angles {Settings.Universal.Angles:F3}, place {Settings.Universal.Place:F4}");
                Settings.RigOn.ConfigFile.SaveOnConfigSet = false;
                run.Stage("settings page", 120);
                yield return run.OpenSettings(Settings.Page);
                run.Check("only the button of the calibration in use is shown", run.SettingShown(Settings.UniversalButton) != null && Settings.PerGun.Value == false, run.SettingShown(Settings.UniversalButton) ?? "nothing");
                run.Check("the button starts the calibration", run.PressSetting(Settings.UniversalButton) && Setup.State != Setup.Step.Off, Setup.State.ToString());
                Setup.Stop();
                hands = new TestHands();
                yield return TestHands.Frames(60);
                PutLine(0f);
                yield return TestHands.Frames(10);
                foreach (string id in guns)
                {
                    run.Stage(id, 120);
                    yield return run.Guard(id, OneGun(id));
                    yield return Clear();
                }
                if (trace) yield break;
                run.Stage("moving", 120);
                yield return run.Guard("moving", Moving());
                yield return Clear();
                run.Stage("shooting", 120);
                yield return run.Guard("shooting", Shooting());
                yield return Clear();
                run.Stage("calibration", 120);
                yield return run.Guard("calibration", Calibrating());
                yield return Clear();
                run.Check("no patch had an error", Guard.Count == 0, Guard.Count + " errors");
                foreach (string row in table) run.Log(row);
            }

            internal IEnumerator Wrist()
            {
                run.Stage("wait for the Hub", 900);
                yield return run.WaitForHub();
                yield return run.WaitSettled();
                Settings.RigOn.ConfigFile.SaveOnConfigSet = false;
                yield return run.OpenWristSettings(Settings.Page);
                yield return TestHands.Frames(20);
                yield return run.WristMenuPicture("page");
                run.Check("the universal button is shown", run.WristSettingShown(Settings.UniversalButton) != null, run.WristSettingShown(Settings.UniversalButton) ?? "nothing");
                run.Check("the toggle is pressed on the wrist", run.PressWristSetting(Settings.Page.Rows[0]) && !Settings.RigOn.Value, "gun rig " + Settings.RigOn.Value);
                Settings.PerGun.Value = true;
                yield return TestHands.Frames(20);
                yield return run.WristMenuPicture("pergun");
                run.Check("the held-gun button starts its calibration and turns the rig on", run.PressWristSetting(Settings.PerGunButton) && Setup.State != Setup.Step.Off && Setup.ForGun && Settings.RigOn.Value, Setup.State.ToString());
                Setup.Stop();
                run.CloseWristMenu();
            }

            // The controller goes where the calibration has the sight line pass 2 cm under the head's centre, level.
            void PutLine(float side)
            {
                Vector3 ahead = Vector3.ProjectOnPlane(hands.Head.forward, Vector3.up).normalized;
                Quaternion rot = Quaternion.LookRotation(ahead, Vector3.up);
                line = new Pose(hands.Head.position - ahead * 0.10f + rot * new Vector3(side, 0f, 0f), rot);
                var c = Settings.Universal;
                hands.Put(XRHand.Right, new Pose(line.position - rot * c.Place, rot * Quaternion.Inverse(Quaternion.Euler(c.Angles))));
            }

            IEnumerator Clear()
            {
                hands.Let(XRHand.Right);
                hands.Let(XRHand.Left);
                yield return TestHands.Frames(3);
                if (item != null) Object.Destroy(item);
                item = null;
                yield return TestHands.Frames(3);
                run.ClearEverything();
                yield return TestHands.Frames(3);
            }

            // The object that aims the gun now: the gun's own, or its compound body's.
            bool Find()
            {
                var own = item.GetComponentInChildren<FirearmBase>(true);
                aim = own != null ? own.AimingRoot : null;
                if (aim == null) return false;
                root = aim.interactable.Root;
                main = GameAccess.MainGrip(aim);
                return main != null;
            }

            IEnumerator Take(string id)
            {
                item = null;
                yield return run.Spawn(id, line.position + line.forward * 0.6f - Vector3.up * 0.1f, g => item = g);
                if (item == null) { run.Check(id + ": spawned", false); yield break; }
                yield return TestHands.Frames(5);
                if (!run.Check(id + ": has a main grip", Find())) { item = null; yield break; }
                root.Rigidbody.transform.SetPositionAndRotation(line.position + line.forward * 0.6f, line.rotation);
                yield return null;
                hands.Grab(XRHand.Right, root, main);
                yield return TestHands.Frames(40);
                Find();
            }

            string Model => Gun.Of(aim).Model;

            // How far the drawn gun's sight line is from its place: metres and degrees.
            bool Off(out float metres, out float degrees)
            {
                metres = degrees = 999f;
                Find();
                if (!Gun.Of(aim).TryFrame(root.transform, main, out Pose f)) return false;
                metres = Vector3.Distance(root.transform.position + root.transform.rotation * f.position, line.position);
                degrees = Quaternion.Angle(root.transform.rotation * f.rotation, line.rotation);
                // and the gun itself points down the line, upright
                if (Quaternion.Angle(GunPose().rotation, line.rotation) > 1.5f) degrees = Quaternion.Angle(GunPose().rotation, line.rotation);
                return true;
            }

            Pose GunPose() { var g = item.GetComponentInChildren<FirearmBase>(true).transform; return new Pose(g.position, g.rotation); }

            static string Diff(Pose a, Pose b, out bool same, float mm = 1f, float deg = 0.1f)
            {
                float d = Vector3.Distance(a.position, b.position) * 1000f, r = Quaternion.Angle(a.rotation, b.rotation);
                same = d < mm && r < deg;
                return $"{d:0.00} mm, {r:0.000} degrees";
            }

            IEnumerator OneGun(string id)
            {
                yield return Take(id);
                if (item == null) yield break;
                bool held = hands.Right.HoldingInteractable != null && main.IsBeingHeld;
                if (!run.Check(id + ": held by its main grip", held)) yield break;
                bool stock = GameAccess.FirstStock(aim) != null;
                bool pump = Gun.Of(aim).IsPump;

                if (!stock || pump)
                {
                    // Held as without the mod?
                    Settings.ExcludePumps.Value = true;
                    yield return TestHands.Frames(120);
                    Pose with = GunPose();
                    Settings.RigOn.Value = false;
                    Settings.NoVirtualStock.Value = false;
                    yield return TestHands.Frames(120);
                    Pose without = GunPose();
                    Settings.RigOn.Value = true;
                    Settings.NoVirtualStock.Value = true;
                    bool like = Same(with, without, out string how);
                    run.Check(id + ": held as without gun rig", like, $"{Model}, stock {stock}: {how}");
                    Settings.ExcludePumps.Value = false;
                    if (!stock) yield break;
                }

                bool cocked = false;
                if (item.GetComponentInChildren<BreachLoadingFirearm>() != null)
                {
                    yield return run.Arms.Cock(item, ok => cocked = ok);
                    var hammers = item.GetComponentInChildren<BreachLoadingFirearm>().hammers;
                    if (!cocked && hammers != null)
                        for (int i = 0; i < hammers.Count; i++)
                        {
                            hammers[i].SetPosition(1f);
                            yield return TestHands.Frames(5);
                            cocked = hammers[i].IsCocked;
                        }
                    yield return TestHands.Frames(20);
                }
                yield return TestHands.Frames(20);
                bool got = Off(out float m, out float d);
                var gun = Gun.Of(aim);
                string source = gun.HasOptic ? "optic" : SightLines.HasIrons(gun.Model) ? "measured" : SightLines.TryGet(gun.Model, out _, out _) ? "rail" : "front sight or default";
                run.Check(id + ": its sight line is at its place", got && m < 0.001f && d < 0.1f, $"{gun.Model} ({source}): {m * 1000f:0.00} mm, {d:0.000} degrees");
                table.Add($"{id} {gun.Model} {source} cocked {cocked}");
                Vector3 eye = line.position + line.forward * 0.10f;
                yield return run.Picture("sight_" + id, eye, eye + line.forward, 14f);
                yield return run.Picture("side_" + id, eye + line.rotation * new Vector3(0.9f, 0f, 0.3f), eye + line.forward * 0.3f, 60f);

                yield return OffHand(id);
                yield return Fold(id);
                yield return Open(id);
            }

            static bool Same(Pose a, Pose b, out string how) { how = Diff(a, b, out bool same, 0.1f, 0.02f); return same; }

            GrabPoint ForeGrip()
            {
                foreach (var list in new[] { aim.builtInGrips, (IList<Grip>)aim.AttachedGrips })
                    foreach (var g in list)
                        if (g != null && !g.IsMainGrip && g.IsAimable && g.grabPoint != null && g.grabPoint.isActiveAndEnabled) return g.grabPoint;
                return null;
            }

            IEnumerator OffHand(string id)
            {
                Find();
                var fore = ForeGrip();
                if (fore == null) { run.Log(id + ": no fore grip"); yield break; }
                Pose before = GunPose();
                Vector3 at = fore.transform.position;
                hands.Put(XRHand.Left, new Pose(at, line.rotation));
                yield return TestHands.Frames(5);
                hands.Grab(XRHand.Left, root, fore);
                yield return TestHands.Frames(30);
                bool both = hands.Left.HoldingInteractable != null;
                hands.Put(XRHand.Left, new Pose(at + line.rotation * new Vector3(0.08f, 0.08f, 0f), line.rotation));
                yield return TestHands.Frames(30);
                string how = Diff(before, GunPose(), out bool same);
                run.Check(id + ": the off hand does not move it", both && same, $"off hand holds {both}: {how}");
                hands.Let(XRHand.Left);
                hands.Put(XRHand.Left, new Pose(line.position + line.rotation * new Vector3(-0.4f, -0.6f, 0.1f), line.rotation));
                yield return TestHands.Frames(30);
                how = Diff(before, GunPose(), out same);
                run.Check(id + ": it stays when the off hand lets go", same, how);
            }

            IEnumerator Fold(string id)
            {
                Find();
                Component part = null;
                string field = null;
                float to = 1f;
                foreach (var f in aim.GetComponentsInChildren<FoldingStock>()) { part = f; field = "PosNrm"; }
                if (part == null)
                {
                    var stock = GameAccess.FirstStock(aim);
                    part = stock.GetComponent<FoldingSight>();
                    field = "FoldedPos";
                    // spawned folded or unfolded: go to the other end
                    if (part != null) to = (float)TestHands.Get(part, "foldedPosNrm") > 0.5f ? 0f : 1f;
                }
                else to = (float)TestHands.Get(TestHands.Get(part, "_stockSim"), "position") > 0.5f ? 0f : 1f;
                if (part == null) yield break;
                Pose before = GunPose();
                Vector3 stockBefore = GameAccess.FirstStock(aim).WorldStockPoint;
                var save = (ISavableState)part;
                object state = System.Activator.CreateInstance(save.SavableStateType, true);
                save.SavableStateType.GetField(field).SetValue(state, to);
                save.RestoreState(default, (SavedStateBase)state);
                yield return TestHands.Frames(40);
                float moved = Vector3.Distance(stockBefore, GameAccess.FirstStock(aim).WorldStockPoint);
                string how = Diff(before, GunPose(), out bool same, 3f, 0.1f);
                run.Check(id + ": folding the stock does not move the gun", same && moved > 0.05f, $"gun {how}, stock {moved * 100f:0.0} cm");
                yield return run.Picture("fold_" + id, line.position + line.rotation * new Vector3(0.9f, 0f, 0.4f), line.position + line.forward * 0.4f, 60f);
            }

            IEnumerator Open(string id)
            {
                var gun = item.GetComponentInChildren<BreachLoadingFirearm>();
                if (gun == null || gun.breachLoadingType != BreachLoadingFirearm.BreachLoadingTypes.BreakAction || gun.breakActionHinge == null) yield break;
                for (int two = 0; two < 2; two++)
                {
                    string how2 = two == 0 ? "one hand" : "both hands";
                    Find();
                    Pose before = GunPose();
                    Vector3 at = Vector3.zero;
                    if (two == 1)
                    {
                        var fore = ForeGrip();
                        if (fore == null) yield break;
                        at = fore.transform.position;
                        hands.Put(XRHand.Left, new Pose(at, line.rotation));
                        yield return TestHands.Frames(5);
                        hands.Grab(XRHand.Left, fore.GetComponentInParent<Interactable>() ?? root, fore);
                        yield return TestHands.Frames(20);
                    }
                    var input = Singleton<Footlong.Input>.I;
                    float worstM = 0f, worstD = 0f, open = 0f, next = 0f;
                    float start = Time.time;
                    while (Time.time < start + 2f)
                    {
                        float t = Time.time - start;
                        input.rightSecondaryButton_raw = t < 0.6f;
                        if (two == 1) hands.Put(XRHand.Left, new Pose(at - Vector3.up * Mathf.Min(0.2f, t * 0.25f) - line.forward * Mathf.Min(0.05f, t * 0.06f), line.rotation));
                        yield return null;
                        Pose now = GunPose();
                        worstM = Mathf.Max(worstM, Vector3.Distance(before.position, now.position));
                        worstD = Mathf.Max(worstD, Quaternion.Angle(before.rotation, now.rotation));
                        open = Mathf.Max(open, gun.breakActionHinge.HingePosNrm);
                        if (trace && Time.time > next)
                        {
                            next = Time.time + 0.1f;
                            Vector3 r = (Quaternion.Inverse(line.rotation) * now.rotation).eulerAngles, p = Quaternion.Inverse(line.rotation) * (now.position - before.position);
                            run.Log($"   {t:0.00} s hinge {gun.breakActionHinge.HingePosNrm:0.00} rot {r:F1} moved {p * 1000f:F1} mm, ");
                        }
                    }
                    Pose end = GunPose();
                    // The off hand pulls the barrel on past its stop, which turns the gun a little, as it would a real one.
                    string rest = Diff(before, end, out bool same, two == 0 ? 1f : 5f, two == 0 ? 0.1f : 2f);
                    run.Check($"{id}: opened with {how2} it stays on target", same && open > 0.3f,
                        $"open {open:0.00}, at the end {rest}, at most {worstM * 1000f:0.0} mm, {worstD:0.00} degrees");
                    yield return run.Picture($"open{two + 1}_{id}", line.position + line.rotation * new Vector3(0.9f, 0f, 0.4f), line.position + line.forward * 0.4f, 60f);
                    hands.Let(XRHand.Left);
                    hands.Put(XRHand.Left, new Pose(line.position + line.rotation * new Vector3(-0.4f, -0.6f, 0.1f), line.rotation));
                    gun.breakActionHinge.Lock();
                    yield return TestHands.Frames(40);
                    bool got = Off(out float m, out float d);
                    run.Check($"{id}: shut again ({how2}), its sight line is at its place", got && m < 0.001f && d < 0.1f, $"{m * 1000f:0.00} mm, {d:0.000} degrees");
                }
            }

            // The gun in each picture against the hand in that picture, while the hand swings.
            IEnumerator Moving()
            {
                yield return Take("AKM");
                if (item == null) yield break;
                Pose rest = new Pose(hands.Right.controller.position, hands.Right.controller.rotation);
                var end = new WaitForEndOfFrame();
                float[] worst = new float[2], angle = new float[2];
                for (int k = 0; k < 2; k++)
                {
                    float start = Time.time;
                    while (Time.time < start + 2f)
                    {
                        float t = Time.time - start;
                        hands.Put(XRHand.Right, new Pose(rest.position + line.rotation * new Vector3(Mathf.Sin(t * 5f) * 0.12f, Mathf.Sin(t * 7f) * 0.06f, 0f),
                            Quaternion.AngleAxis(Mathf.Sin(t * 4f) * 20f, Vector3.up) * rest.rotation));
                        yield return end;
                        Transform c = hands.Right.controller;
                        var cal = Settings.Universal;
                        Quaternion aim = c.rotation * Quaternion.Euler(cal.Angles);
                        Gun.Of(this.aim).TryFrame(root.transform, main, out Pose f);
                        if (t < 0.5f) continue;
                        worst[k] = Mathf.Max(worst[k], Vector3.Distance(root.transform.position + root.transform.rotation * f.position, c.position + aim * cal.Place));
                        angle[k] = Mathf.Max(angle[k], Quaternion.Angle(root.transform.rotation * f.rotation, aim));
                    }
                }
                run.Check("a swung gun is in the hand in every picture", worst[1] < 0.002f && angle[1] < 0.2f, $"at most {worst[1] * 1000f:0.0} mm, {angle[1]:0.00} degrees");
                PutLine(0f);
                yield return TestHands.Frames(40);

                Find();
                var fore = ForeGrip();
                hands.Put(XRHand.Left, new Pose(fore.transform.position, line.rotation));
                yield return TestHands.Frames(10);
                hands.Grab(XRHand.Left, root, fore);
                yield return TestHands.Frames(40);
                Pose before = GunPose();
                hands.Let(XRHand.Right);
                yield return TestHands.Frames(60);
                string how = Diff(before, GunPose(), out bool same, 10f, 2f);
                run.Check("the trigger hand lets go: the gun stays in the off hand", same && hands.Left.HoldingInteractable != null, how);
                hands.Grab(XRHand.Right, root, main);
                yield return TestHands.Frames(40);
                bool got = Off(out float m, out float d);
                run.Check("and is back on its line when the trigger hand takes it again", got && m < 0.001f && d < 0.1f, $"{m * 1000f:0.00} mm, {d:0.000} degrees");
            }

            IEnumerator Shooting()
            {
                // The line goes from the eye to the shoulder's side: the stock's own shoulder test needs the butt there.
                yield return Take("AKM");
                if (item == null) yield break;
                yield return TestHands.Frames(60);
                float with = GameAccess.StockBlend(aim);
                Vector3 butt = GameAccess.FirstStock(aim).WorldStockPoint - hands.Head.position;
                run.Log($"the butt is {hands.Head.InverseTransformDirection(butt):F3} from the head, stock blend {with:0.00}");
                run.Check("the shoulder test runs on the rig pose", with > 0.5f, $"stock blend {with:0.00}");
                run.Check("the virtual stock is off", !aim.VirtualStockActive);

                // Loaded in the hand: the kit's own way to hold a gun still also takes its recoil away.
                GameObject mag = null;
                string magId = run.Arms.MagazineFor("AKM"), round = run.Arms.RoundFor("AKM");
                yield return run.Spawn(magId, item.transform.position + Vector3.right * 0.4f, g => mag = g);
                run.Arms.Fill(mag, round);
                bool seated = false, ready = false;
                yield return run.Arms.Insert(item, mag, ok => seated = ok);
                yield return run.Arms.Chamber(item, ok => ready = ok);
                yield return run.Arms.Selector(item, SelfTestFireMode.Semi);
                yield return TestHands.Frames(60);
                run.Check("the AKM is loaded in the hand", seated && ready && hands.Right.HoldingInteractable != null, run.Arms.LiveRounds(item) + " rounds, kinematic " + root.Rigidbody.isKinematic);
                float[] kick = new float[2], turn = new float[2];
                for (int k = 0; k < 2; k++)
                {
                    // the second shot with the mod off, for the size of the kick
                    Settings.RigOn.Value = Settings.NoVirtualStock.Value = k == 0;
                    yield return TestHands.Frames(90);
                    int before = run.Arms.LiveRounds(item);
                    Pose still = GunPose();
                    var input = Singleton<Footlong.Input>.I;
                    float start = Time.time;
                    while (Time.time < start + 2f)
                    {
                        input.rightTrigger_raw = Time.time < start + 0.1f ? 1f : 0f;
                        yield return null;
                        Pose now = GunPose();
                        kick[k] = Mathf.Max(kick[k], Vector3.Distance(still.position, now.position));
                        turn[k] = Mathf.Max(turn[k], Quaternion.Angle(still.rotation, now.rotation));
                    }
                    run.Check(k == 0 ? "one shot was fired" : "one shot was fired with the mod off", run.Arms.LiveRounds(item) == before - 1, $"{before} rounds, then {run.Arms.LiveRounds(item)}");
                    string how = Diff(still, GunPose(), out bool back);
                    if (k == 0) run.Check("the gun comes back after the kick", kick[0] > 0.001f && back, how);
                }
                Settings.RigOn.Value = Settings.NoVirtualStock.Value = true;
                run.Check("the kick is like the game's own", turn[0] < turn[1] * 1.5f && turn[0] > turn[1] * 0.5f,
                    $"with the mod {kick[0] * 1000f:0.0} mm, {turn[0]:0.00} degrees, without it {kick[1] * 1000f:0.0} mm, {turn[1]:0.00} degrees");
            }

            IEnumerator Calibrating()
            {
                yield return Take("AKM");
                if (item == null) yield break;
                var saved = Settings.Universal;
                var input = Singleton<Footlong.Input>.I;
                Setup.Start(false);
                input.leftTrigger_raw = input.rightTrigger_raw = 0f;
                yield return TestHands.Frames(5);
                run.Check("the calibration is on, with its label", Setup.State == Setup.Step.Adjust && Setup.Label != null, Setup.State.ToString());
                yield return run.Picture("setup", hands.Head.position, hands.Head.position + hands.Head.forward, 60f);
                float t = 0f;
                bool blocked = true;
                for (; t < 1f; t += Time.unscaledDeltaTime)
                {
                    input.rightStick_raw = new Vector2(0f, 1f);
                    yield return null;
                    blocked &= input.rightStick == Vector2.zero;
                }
                float turned = Settings.Universal.Angles.x - saved.Angles.x;
                run.Check("the right stick turns the gun, and the game does not see the stick", blocked && turned < -5f && turned > -25f, $"{turned:0.0} degrees in {t:0.0} s, blocked {blocked}");
                input.rightStick_raw = Vector2.zero;
                input.rightPrimaryButton_raw = true;
                yield return TestHands.Frames(2);
                input.rightPrimaryButton_raw = false;
                yield return TestHands.Frames(2);
                run.Check("A changes to the position", Setup.Text().Contains("POSITION"), Setup.Text().Replace("\n", " / "));
                float up = Settings.Universal.Place.y;
                for (t = 0f; t < 1f; t += Time.unscaledDeltaTime) { input.rightStick_raw = new Vector2(0f, 1f); yield return null; }
                input.rightStick_raw = Vector2.zero;
                float raised = Settings.Universal.Place.y - up;
                run.Check("the right stick lifts the gun", raised > 0.02f && raised < 0.08f, $"{raised * 100f:0.0} cm");
                for (int i = 0; i < 5; i++) { input.leftTrigger_raw = input.rightTrigger_raw = 1f; yield return null; }
                run.Check("both triggers save", Setup.State == Setup.Step.Done, Setup.State.ToString());
                input.leftTrigger_raw = input.rightTrigger_raw = 0f;
                yield return TestHands.Frames(5);
                run.Check("then the calibration is over", Setup.State == Setup.Step.Off && Setup.Label == null, Setup.State.ToString());
                Settings.Universal = saved;

                Settings.PerGun.Value = true;
                Settings.SetOwn("FA_CLB_AKM", new Calibration { Angles = new Vector3(5f, 0f, 0f) });
                yield return TestHands.Frames(30);
                Off(out _, out float d);
                run.Check("a gun's own correction is added", Mathf.Abs(d - 5f) < 0.1f, $"{d:0.00} degrees");
                Settings.Save();
                Settings.PerGun.Value = false;
                yield return TestHands.Frames(30);
                Off(out _, out d);
                run.Check("and is left out with per-gun calibration off", d < 0.1f, $"{d:0.00} degrees");
            }
        }
    }
}
