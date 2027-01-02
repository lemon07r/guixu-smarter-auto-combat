using Xgame.Domain.Cultivation;
using System.Reflection;
using Godot;
using HarmonyLib;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Modding;
namespace Probe;
// Disposable test mod used by run.sh. Never ship it.
public static class ProbeMod
{
    static bool started; static GameBootstrap B = null!;
    static readonly string Dir = System.Environment.GetEnvironmentVariable("PROBE_DIR")!;
    static readonly string Tag = System.Environment.GetEnvironmentVariable("PROBE_LANG") ?? "zh";
    [ModInitializer] public static void Init() =>
        new Harmony("zz.probe").Patch(AccessTools.Method(typeof(GameBootstrap), "_Process"), postfix: new HarmonyMethod(typeof(ProbeMod), nameof(Tick)));
    static void Tick(GameBootstrap __instance)
    {
        if (started) return;
        var router = F<ScreenRouter>(__instance, "_screenRouter");
        if (router?.CurrentControl == null || F<object>(__instance, "_worldCreation") == null) return;
        started = true; B = __instance; _ = Run(router);
    }
    static T? F<T>(object o, string n) where T : class => (AccessTools.Field(o.GetType(), n)?.GetValue(o) ?? AccessTools.Property(o.GetType(), n)?.GetValue(o)) as T;
    static object? Call(object o, string n, params object?[] a)
    {
        var m = o.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).First(x => x.Name == n && x.GetParameters().Length >= a.Length);
        var ps = m.GetParameters(); var all = ps.Select((p, i) => i < a.Length ? a[i] : p.DefaultValue).ToArray();
        return m.Invoke(o, all);
    }
    static void Log(string s) => Console.WriteLine("PROBE " + s);
    static async Task Wait(int frames) { for (int i = 0; i < frames; i++) await B.ToSignal(B.GetTree(), SceneTree.SignalName.ProcessFrame); }
    static async Task Shot(string n)
    {
        await Wait(20); foreach (var t in All(B.GetTree().Root).OfType<CanvasItem>().Where(x => x.GetType().Name is "DialogueBox" && x.Visible)) t.Hide(); await Wait(3); await B.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        B.GetViewport().GetTexture().GetImage().SavePng($"{Dir}/{Tag}-{n}.png"); Log("shot " + n);
    }
    static async Task KeyPress(Key k)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true }); await Wait(4);
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false }); await Wait(4);
    }
    static IEnumerable<Node> All(Node n) { yield return n; foreach (var c in n.GetChildren()) foreach (var d in All(c)) yield return d; }
    static List<Button> Buttons(string prefix) => All(B.GetTree().Root).OfType<Button>().Where(b => b.IsVisibleInTree() && b.Name.ToString().StartsWith(prefix)).ToList();
    static async Task Step(string n, Func<Task> f) { try { Log("begin " + n); await f(); } catch (Exception e) { Log("FAIL " + n + " " + e); } }
    static async Task Run(ScreenRouter router)
    {
        for (int i = 0; i < 6000 && !(System.IO.File.ReadAllText(Dir + "/../run-" + Tag + ".log").Contains("menu-ready")); i += 30) await Wait(30);
        await Wait(120); Log("screen " + router.CurrentControl?.GetType().Name); await Shot("00-menu");
        foreach (var b in Buttons("").Where(b => b.Text is "知道了" or "Got it")) b.EmitSignal(BaseButton.SignalName.Pressed);
        await Step("keys", async () => { foreach (var (k, n) in new[] { (Key.F6, "F6"), (Key.F7, "F7"), (Key.F8, "F8") }) { await KeyPress(k); await Shot("01-panel-" + n); Log(n + " top nodes " + string.Join(",", B.GetTree().Root.GetChildren().Concat(B.GetChildren()).TakeLast(4).Select(x => x.Name + ":" + x.GetType().Name))); await KeyPress(k); await Wait(5); } });
        await Step("world", async () =>
        {
            Call(B, "CreateWorldForDiagnostics", 4242); await Wait(10);
            var w = F<WorldSnapshot>(B, "_activeWorld")!; var content = F<IContentCatalog>(B, "_content")!;
            foreach (var disc in new[] { "炼丹", "炼器", "符箓", "阵法" })
            {
                var recipes = content.CraftingRecipes.All.Where(r => r.CraftDiscipline == disc).ToList();
                Log(disc + " recipes " + recipes.Count + " tags " + string.Join(",", content.CraftingRecipes.All.SelectMany(r => r.FacilityTags).Distinct().Take(20)));
                var hit = content.LocationInteriors.SelectMany(i => i.Slots.Select(s => (i, s))).Where(x => x.s.ActionList.Contains("facility.craft") && recipes.Any(r => CraftFacilityRules.Allows(x.s.FacilityTagList, r.FacilityTags)))
                    .OrderByDescending(x => x.s.ProvidedTools.Count).ToList();
                Log($"{disc} slots {hit.Count} first {(hit.Count > 0 ? hit[0].i.LocationId + "/" + hit[0].s.Id + " tools " + string.Join(",", hit[0].s.ProvidedTools) : "")}");
                if (hit.Count == 0) continue;
                await Step("room " + disc, () => Room(router, w, content, disc, hit.Select(h => (h.i.LocationId, h.s)).ToList()));
            }
        });
        await Step("comms", () => Comms(router));
        Log("DONE"); B.GetTree().Quit();
    }
    // Opens the Comms Talisman the way the HUD button does, without and with a pending gift.
    static async Task Comms(ScreenRouter router)
    {
        foreach (bool gift in new[] { false, true })
        {
            var w = F<WorldSnapshot>(B, "_activeWorld")!; var content = F<IContentCatalog>(B, "_content")!;
            var sender = w.Characters.First(c => c.PersonId != w.PlayerPersonId && c.IsAlive);
            var item = content.Items.All.First(i => i.Tier == 1 && i.BaseValueStones > 0 && !i.IsBound);
            var letters = gift ? new[] { new PlayerLetter("probe.gift", "gift", sender.PersonId, w.CurrentDate, "craft:made", Gift: new ItemStack(item.Id, 1)) } : Array.Empty<PlayerLetter>();
            Call(B, "AdoptWorld", w with { Letters = letters }); router.Navigate(ScreenId.Location); await Wait(120);
            var desk = F<CommsDesk>(router.CurrentControl!, "_commsDesk")!; string n = gift ? "61-comms-gift" : "60-comms";
            desk.Open(); await Wait(20);
            var rows = All(desk.Panel).FirstOrDefault(x => x.Name == "CommsList")?.GetChildCount() ?? 0;
            var thread = All(desk.Panel).OfType<Control>().Any(x => x.Name == "CommsThreadPane" && x.IsVisibleInTree());
            Log((desk.Panel.IsVisibleInTree() && rows > 0 && thread ? "" : "FAIL ") + $"{n}: visible {desk.Panel.IsVisibleInTree()}, {rows} rows, buttons " + string.Join(" | ", Buttons("Smarter").Select(b => b.Name + "=" + b.Text + (b.Disabled ? "(off)" : ""))));
            await Shot(n); desk.Panel.Hide();
        }
    }
    static async Task Room(ScreenRouter router, WorldSnapshot w, IContentCatalog content, string disc, List<(string Loc, LocationSlotDefinition Slot)> hits)
    {
        string P = disc switch { "炼丹" => "10-alchemy", "炼器" => "20-forge", "符箓" => "40-talisman", _ => "50-array" };
        var first = content.CraftingRecipes.All.First(r => r.CraftDiscipline == disc && r.IsForge && CraftFacilityRules.Allows(hits[0].Slot.FacilityTagList, r.FacilityTags));
        var stacks = content.Items.All.Where(i => i.Tier is >= 1 and <= 2 && !i.Id.Contains("egg")).Select(i => new ItemStack(i.Id, 15)).Append(new ItemStack(content.Items.All.First(i => i.Id.Contains("sword") && i.Tier == 1).Id, 1, EntryId: "probe.gear")).ToArray();
        Log("stacks " + stacks.Length); var me = w.PlayerCharacter with { LocationId = hits[0].Loc, Possessions = stacks, LearnedKnowledgeIds = content.CraftingRecipes.All.SelectMany(r => r.KnowledgeIds.Concat(Enumerable.Range(1, 9).SelectMany(t => r.KnowledgeAt(t)))).Distinct().ToList(),
            Crafts = new CraftState(new Dictionary<string, int> { ["炼丹"] = 5, ["炼器"] = 5, ["符箓"] = 5, ["阵法"] = 5 }, new Dictionary<string, int>()) };
        var nw = w with { Characters = w.Characters.Select(c => c.PersonId == w.PlayerPersonId ? me : c).ToList() };
        Call(B, "AdoptWorld", nw); Log("adopted"); router.Navigate(ScreenId.Location); await Wait(240); Log("screen now " + router.CurrentControl?.GetType().Name);
        var screen = router.CurrentControl!; Log("screen " + screen.GetType().Name + " at " + F<WorldSnapshot>(B, "_activeWorld")!.PlayerLocationId);
        Call(screen, "TryOpenBuildingRoom", hits[0].Slot); await Wait(40);
        var room = F<BuildingRoomScene>(screen, "_buildingRoom")!; Log("room visible " + room.IsVisibleInTree()); await Shot(P + "-open");
        var crafting = AccessTools.Property(typeof(BuildingRoomScene), "Crafting")!.GetValue(room)!;
        var known = content.CraftingRecipes.All.Where(r => CraftFacilityRules.Allows(hits[0].Slot.FacilityTagList, r.FacilityTags) && r.CraftDiscipline == disc && r.IsForge && Call(crafting, "RecipeReferenceRejection", me, hits[0].Slot, r) == null).ToList();
        Log("usable recipes " + known.Count + " " + string.Join(",", known.Take(8).Select(r => r.Id)));
        if (known.Count == 0) return;
        if (disc == "炼丹") { Call(room, "ChooseAlchemyRecipe", known.First(r => r.Id == first.Id)); Call(room, "RequestRoomRefresh"); } else Call(room, "FillWorkshopRecipe", known.First(r => r.Id == first.Id), null);
        await Wait(30); await Shot(P + "-recipe");
        var btns = Buttons("CraftOpt"); var names = btns.Select(b => b.Name.ToString()).Distinct().ToList(); Log("mod buttons " + string.Join(" | ", btns.Select(b => b.Name + "=" + b.Text + (b.Disabled ? "(off)" : ""))));
        foreach (var fill in All(room).OfType<Button>().Where(b => b.IsVisibleInTree() && (b.Name.ToString().Contains("Fill") || b.Text is "放入材料" or "自动放入" or "Fill")).Take(3)) Log("fill candidate " + fill.Name + "=" + fill.Text);
        Call(room, disc == "炼丹" ? "FillAlchemy" : "FillForge"); await Wait(20);
        var tray = AccessTools.Field(typeof(BuildingRoomScene), disc == "炼丹" ? "_inputs" : "_forgeInputs")!.GetValue(room) as List<(string ItemId, int Quantity)?>;
        Log("tray " + string.Join(" + ", tray!.Select(x => x is { } v ? v.ItemId + "x" + v.Quantity : "-"))); await Shot(P + "-filled");
        int n = 0;
        foreach (string name in names)
        {
            var b = Buttons(name).FirstOrDefault(); if (b == null || b.Disabled) { Log("gone " + name); continue; }
            b.EmitSignal(BaseButton.SignalName.Pressed); await Wait(10); Log("pressed " + name + " -> " + (GodotObject.IsInstanceValid(b) ? b.Text : "rebuilt")); await Shot($"{P}-btn{n++}-{name}"); if (!name.Contains("Mode_") && !name.Contains("Tier") && !name.Contains("Stat") && !name.Contains("Spec")) { await KeyPress(Key.Escape); await Wait(8); }
            if (!room.IsVisibleInTree()) { Log("room closed after " + name); Call(screen, "TryOpenBuildingRoom", hits[0].Slot); await Wait(20); }
        }
        await Step("commission " + disc, async () =>
        {
            var hired = AccessTools.Field(typeof(BuildingRoomScene), "_commissioned");
            hired.SetValue(room, true); Call(room, "RequestRoomRefresh"); await Wait(20);
            Log("commission buttons " + string.Join(" | ", Buttons("CraftOpt").Select(b => b.Name + "=" + b.Text))); await Shot(P + "-commission");
            hired.SetValue(room, false); Call(room, "RequestRoomRefresh"); await Wait(20);
        });
        await Step("optimizer off " + disc, async () =>
        {
            var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "crafting.optimizer");
            if (mod == null) return;
            var cfg = AccessTools.Property(mod.GetType("CraftingOptimizer.ModConfig"), "Current")!.GetValue(null)!;
            var enabled = AccessTools.Property(cfg.GetType(), "Enabled")!;
            var changed = AccessTools.Method(mod.GetType("CraftingOptimizer.CraftingUiPatches"), "SettingsChanged");
            enabled.SetValue(cfg, false); changed.Invoke(null, null); await Wait(20);
            int off = Buttons("CraftOpt").Count;
            enabled.SetValue(cfg, true); changed.Invoke(null, null); await Wait(20);
            int on = Buttons("CraftOpt").Count;
            Log((off == 0 && on > 0 ? "" : "FAIL ") + $"optimizer toggle: {off} buttons off, {on} on");
        });
        if (disc == "炼器") foreach (string mode in new[] { "refine", "engrave" }) await Step("mode " + mode, async () =>
        {
            AccessTools.Field(typeof(BuildingRoomScene), "_workMode").SetValue(room, mode); AccessTools.Field(typeof(BuildingRoomScene), "_refineEquipment")?.SetValue(room, "probe.gear");
            Call(room, "Refresh"); await Wait(20); Log(mode + " buttons " + string.Join(" | ", Buttons("CraftOpt").Select(b => b.Name + "=" + b.Text))); await Shot("30-" + mode);
        });
    }
}
