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
        await Wait(120); Log("screen " + router.CurrentControl?.GetType().Name + " window " + B.GetWindow().Size + " canvas " + B.GetViewport().GetVisibleRect().Size); await Shot("00-menu");
        foreach (var b in Buttons("").Where(b => b.Text is "知道了" or "Got it")) b.EmitSignal(BaseButton.SignalName.Pressed);
        await Step("keys", async () => { foreach (var (k, n) in new[] { (Key.F6, "F6"), (Key.F7, "F7"), (Key.F8, "F8"), (Key.F9, "F9") }) { await KeyPress(k); await Shot("01-panel-" + n); Log(n + " top nodes " + string.Join(",", B.GetTree().Root.GetChildren().Concat(B.GetChildren()).TakeLast(4).Select(x => x.Name + ":" + x.GetType().Name))); await KeyPress(k); await Wait(5); } });
        if (System.Environment.GetEnvironmentVariable("PROBE_SAVE") == "1") { await Step("save", () => Saves(router)); Log("DONE"); B.GetTree().Quit(); return; }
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
        await Step("battle", () => Battle(router));
        Log("DONE"); B.GetTree().Quit();
    }
    // A copied save: the game migrates it, then it is saved, loaded and saved again. run.sh compares the files.
    static async Task Saves(ScreenRouter router)
    {
        Call(B, "CreateWorldForDiagnostics", 4242); await Wait(10);
        async Task<bool> Load(int n) => await (Task<bool>)Call(B, "LoadSlotForDiagnosticsAsync", new SaveSlot(SaveSlotKind.Manual, n))!;
        async Task Save(int n) => await (Task)Call(B, "SaveToSlotForDiagnosticsAsync", new SaveSlot(SaveSlotKind.Manual, n))!;
        string Sum() { var w = F<WorldSnapshot>(B, "_activeWorld")!; var p = w.PlayerCharacter; return $"{w.CurrentDate} {p.Realm} stones {p.SpiritStones} items {p.Possessions?.Count} beasts {w.PlayerBeasts.Count()} people {w.Characters.Count} letters {w.LetterList.Count()}"; }
        if (!await Load(1)) { Log("FAIL save did not load"); return; }
        string first = Sum(); Log("save loaded " + first); router.Navigate(ScreenId.Location); await Wait(240); await Shot("80-save-loaded");
        foreach (var (k, n) in new[] { (Key.F6, "F6"), (Key.F7, "F7"), (Key.F8, "F8"), (Key.F9, "F9") }) { await KeyPress(k); await Shot("81-save-" + n); await KeyPress(k); await Wait(5); }
        await Save(2);
        if (!await Load(2)) { Log("FAIL save did not reload"); return; }
        string second = Sum(); Log($"{(first == second ? "" : "FAIL ")}save reloaded {second}"); await Save(3);
        await Pet(Load, Save);
        await Step("choices", () => Choices(router, Load));
        await Step("real rolls", () => RealRolls(router, Load));
        Call(B, "CreateWorldForDiagnostics", 4242); router.Navigate(ScreenId.Location); await Wait(120); await Tips("86-story", new(), story: true);
        await Load(2);
        // Cross a month end with the mods' monthly hooks running.
        await (Task<string>)Call(B, "RestAndReadOldNewsForDiagnostics", 35)!; router.Navigate(ScreenId.Location); await Wait(120); Log("save after 35 days " + Sum()); await Tips("82-save-next-month", new(), story: true); await Save(4);
    }
    // Choice windows on screen: what each option's tooltip says, and a picture with the mouse on the first one.
    static async Task Choices(ScreenRouter router, Func<int, Task<bool>> load)
    {
        var content = F<IContentCatalog>(B, "_content")!;
        await load(2); router.Navigate(ScreenId.Location); await Wait(120);
        var w = F<WorldSnapshot>(B, "_activeWorld")!; var who = w.Characters.First(c => c.PersonId != w.PlayerPersonId && c.IsAlive && c.AgeYears >= 18);
        Call(B, "AdoptWorld", w with { Contracts = w.ContractList.Append(Xgame.Application.Contracting.ContractService.NewLoan("probe.loan", who.PersonId, w.PlayerPersonId, 300, content.LendingModel, w.PlayerLocationId, w.CurrentDate)).ToArray() });
        PendingChoiceEvent? now = null; var screen = router.CurrentControl!; var port = V(V(screen, "Context")!, "World")!; var get = AccessTools.Property(port.GetType(), "GetPendingChoice");
        var original = get.GetValue(port); get.SetValue(port, (Func<PendingChoiceEvent?>)(() => now));
        foreach (string kind in new[] { "debt_at_door", "ransom_at_door", "kin_beast_attack", "road.stranded_youth" }.Where(k => content.Events.ForKind(k) != null))
        {
            var t = content.Events.ForKind(kind)!; now = new PendingChoiceEvent(t.Title, t.Body, t.OptionList, t.Kind, FigurePersonId: who.PersonId);
            var before = Tooltips(); Call(screen, "PresentDoorChoice", false); await Tips("84-choice-" + kind, before);
            now = null; var ui = V(screen, "_ui")!; Call(ui, "ClosePopup"); Call(ui, "Close"); await Wait(20);
        }
        get.SetValue(port, original);
    }
    // Clear Choices' opt-in real results: switched on and off over open choices, then the choice is made and compared.
    static async Task RealRolls(ScreenRouter router, Func<int, Task<bool>> load)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "clear.choices"); if (mod?.GetType("ClearChoices.ModConfig") is not { } type) return;
        var cfg = AccessTools.Property(type, "Current")!.GetValue(null)!; var show = type.GetProperty("ShowRealRolls")!; var content = F<IContentCatalog>(B, "_content")!;
        Log($"{((bool)show.GetValue(cfg)! ? "FAIL " : "")}real rolls off by default");
        void Dismiss(params string[] more) { foreach (var b in Buttons("").Where(b => b.Text is "知道了" or "Got it" || more.Contains(b.Text))) b.EmitSignal(BaseButton.SignalName.Pressed); }
        async Task<string> Hover(Control c) { var on = c.GetViewport().GetFinalTransform() * c.GetGlobalTransformWithCanvas() * (c.Size / 2); foreach (var q in new[] { new Vector2(5, 5), on - new Vector2(3, 0), on }) { Input.ParseInputEvent(new InputEventMouseMotion { Position = q, GlobalPosition = q }); await Wait(20); } return c.TooltipText; }
        async Task<Dictionary<string, (Button B, string Tip)>> Options(string shot, Func<Button, bool> mine)
        {
            var result = new Dictionary<string, (Button, string)>(); List<Button> Found() => Buttons("").Where(b => b.TooltipText.Length > 0 && mine(b)).ToList();
            for (int i = 0; i < 90 && Found().Count == 0; i++) { await Wait(10); Dismiss(); }
            foreach (var c in Found().AsEnumerable().Reverse())
            {
                show.SetValue(cfg, false); string off = await Hover(c); show.SetValue(cfg, true); string real = await Hover(c); show.SetValue(cfg, false); string back = await Hover(c); show.SetValue(cfg, true); var master = type.GetProperty("Enabled")!; master.SetValue(cfg, false); string none = await Hover(c); master.SetValue(cfg, true); real = await Hover(c); if (none.Contains("真实") || none.Contains("Real ")) Log("FAIL real result shown with the mod off: " + c.Name);
                result[c.Name] = (c, real); Log($"{(back == off && !off.Contains("真实") && !off.Contains("Real ") ? "" : "FAIL ")}real {shot} {c.Name}: {(off == real ? "same with it on" : "changes with it on")}: " + real.Replace("\n", " / "));
            }
            await Wait(60); await B.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); B.GetViewport().GetTexture().GetImage().SavePng($"{Dir}/{Tag}-{shot}.png"); return result;
        }
        try
        {
            async Task<HashSet<ulong>> Map() { router.Navigate(ScreenId.EastRidgeMap); await Wait(150); for (int i = 0; i < 6; i++) { Dismiss(); await Wait(10); } return Tooltips(); }
            var preview = AccessTools.Method(mod.GetType("ClearChoices.RoadEventPreviewer"), "BuildPreviews")!; WorldSnapshot World() => F<WorldSnapshot>(B, "_activeWorld")!;
            await load(2); var before = await Map(); Log("real encounter " + Call(B, "SeedTravelEncounterForDiagnostics", "")); Call(router.CurrentControl!, "PresentPendingChoiceForDiagnostics"); await Wait(60);
            var beast = await Options("87-real-beast", b => !before.Contains(b.GetInstanceId()));
            var away = beast.Values.FirstOrDefault(o => o.Tip.Contains("脱身成功") || o.Tip.Contains("被追上") || o.Tip.Contains("Real Result")); Log($"{(away.B == null ? "FAIL " : "")}real beast options {beast.Count}");
            foreach (var (what, marks) in new[] { ("pouch", new[] { "袋中", "Inside ·" }), ("contest", new[] { "真实结果：", "Real Result:" }) })
            {
                await load(2); before = await Map(); string? kind = null, id = null, tip = null; int asked = 0;
                show.SetValue(cfg, true);
                foreach (var t in content.Events.All.Where(t => t.Kind.StartsWith("road.") && !t.HasDialogue))
                {
                    Call(B, "SeedRoadEventForDiagnostics", t.Kind); if (Call(B, "GetPendingChoice") is not PendingChoiceEvent c || c.Kind != t.Kind || c.Dialogue != null) continue; asked++;
                    var hit = ((IEnumerable<KeyValuePair<string, string>>)preview.Invoke(null, new object?[] { content, World(), c })!).FirstOrDefault(x => marks.Any(x.Value.Contains) && !(c.Disabled?.ContainsKey(x.Key) ?? false));
                    if (hit.Key != null) { (kind, id, tip) = (t.Kind, c.Options.First(o => o.Id == hit.Key).Label, hit.Value); break; }
                }
                if (kind == null) { Log($"FAIL real {what}: none in {asked} events"); continue; }
                Call(router.CurrentControl!, "PresentPendingChoiceForDiagnostics"); await Wait(60); var found = await Options("88-real-" + what, b => !before.Contains(b.GetInstanceId()));
                var pick = found.Values.FirstOrDefault(o => marks.Any(o.Tip.Contains)); if (pick.B == null) { Log($"FAIL real {what} {kind}: {id} shows nothing on screen"); continue; }
                var was = World(); var ids = was.LootContainerList.Select(x => x.Id).ToHashSet(); pick.B.EmitSignal(BaseButton.SignalName.Pressed); await Wait(150);
                var now = World(); var bag = now.LootContainerList.FirstOrDefault(x => !ids.Contains(x.Id));
                var names = bag == null ? new List<(string Label, string Value)>() : ((IEnumerable<(string Label, string Value)>)AccessTools.Method(mod.GetType("ClearChoices.RealRolls"), "Contents")!.Invoke(null, new object[] { bag, content })!).ToList();
                var missing = names.Where(n => !pick.Tip.Contains(n.Label)).Select(n => n.Label).ToList();
                Log($"{(missing.Count > 0 || what == "pouch" && bag == null ? "FAIL " : "")}real {what} {kind} chosen: stones {was.PlayerCharacter.SpiritStones} then {now.PlayerCharacter.SpiritStones}, mood {was.PlayerCharacter.Mood} then {now.PlayerCharacter.Mood}, bag {string.Join(", ", names.Select(n => n.Label + n.Value))}, missing {string.Join(",", missing)}, says {string.Join(" / ", All(B.GetTree().Root).OfType<Label>().Where(l => l.IsVisibleInTree() && l.Text.Length > 12).Select(l => l.Text).TakeLast(4))}");
                await Shot("88-real-" + what + "-after");
            }
            await load(2); var w = F<WorldSnapshot>(B, "_activeWorld")!; string seed = "probe|samsara"; var record = new SamsaraRecord(Trips: 1, Journey: new SamsaraJourney(seed, w.CurrentDate, Xgame.Application.Samsara.SamsaraFacts.Of(w, content, seed)));
            Call(B, "AdoptWorld", w with { Characters = w.Characters.Select(c => c.PersonId == w.PlayerPersonId ? c with { Samsara = record } : c).ToList() });
            var lamp = ((IReadOnlyList<SamsaraBirth>)Call(B, "SamsaraLamps")!)[0]; Log($"real samsara begins {Call(B, "BeginSamsaraLife", lamp.Id)} as {lamp.Id}"); router.Navigate(ScreenId.Samsara);
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < 300 && Buttons("SamsaraOption_").Count == 0; i++) { await Wait(10); Dismiss("下一年", "Next Year", "Next year"); }
                await Wait(40); var asked = await Options("89-real-samsara-" + round, b => b.Name.ToString().StartsWith("SamsaraOption_")); if (asked.Count == 0) { Log("FAIL real samsara asked nothing"); break; }
                var life = F<Xgame.Application.Samsara.SamsaraLife>(B, "_samsaraLife")!; int picks = life.Picks.Count; asked["SamsaraOption_0"].B.EmitSignal(BaseButton.SignalName.Pressed); await Wait(20);
                var row = life.Picks.LastOrDefault(); bool right = life.Picks.Count == picks + 1 && asked["SamsaraOption_0"].Tip.Contains(Tag == "zh" ? $"，+{row!.Wisdom} 阅历" : $", +{row!.Wisdom} experience"); Log($"{(right ? "" : "FAIL ")}real samsara chosen: {row?.How} +{row?.Wisdom} back {row?.Back}"); if (life.Over) break;
            }
        }
        finally { show.SetValue(cfg, false); }
    }
    static HashSet<ulong> Tooltips() => All(B.GetTree().Root).OfType<Control>().Where(c => c.IsVisibleInTree() && c.TooltipText.Length > 0).Select(c => c.GetInstanceId()).ToHashSet();
    static async Task Tips(string shot, HashSet<ulong> before, bool story = false)
    {
        List<Control> Found() => All(B.GetTree().Root).OfType<Control>().Where(c => c.IsVisibleInTree() && c.TooltipText.Length > 0 && !before.Contains(c.GetInstanceId()) && (!story || c.Name.ToString().StartsWith("StoryChoice_"))).ToList();
        for (int i = 0; i < 40 && Found().Count == 0; i++) { await Wait(10); foreach (var b in Buttons("").Where(b => b.Text is "知道了" or "Got it")) b.EmitSignal(BaseButton.SignalName.Pressed); if (story) await KeyPress(Key.Space); }
        // Story options are previewed on the first hover, so hover each one before reading it. The first stays on the picture.
        var found = Found(); if (found.Count == 0) Log($"save tip {shot}: none. Buttons " + string.Join(",", Buttons("").Select(b => b.Name + "=" + b.Text.Replace("\n", "")).TakeLast(12)));
        foreach (var c in found.AsEnumerable().Reverse())
        {
            if (!GodotObject.IsInstanceValid(c)) { Log($"save tip {shot}: option rebuilt"); continue; }
            foreach (int step in new[] { 3, 0 }) { var at = c.GetViewport().GetFinalTransform() * c.GetGlobalTransformWithCanvas() * (c.Size / 2) - new Vector2(step, 0); Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at }); await Wait(step == 0 ? 90 : 5); }
            var choices = story ? AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "clear.choices")?.GetType("ClearChoices.ModConfig") : null;
            if (choices != null && c == found[0])
            {
                var cfg = AccessTools.Property(choices, "Current")!.GetValue(null)!; var show = cfg.GetType().GetProperty("ShowMainlineDialogues")!; var on = c.GetViewport().GetFinalTransform() * c.GetGlobalTransformWithCanvas() * (c.Size / 2);
                async Task<int> Again() { foreach (var q in new[] { new Vector2(5, 5), on - new Vector2(3, 0), on }) { Input.ParseInputEvent(new InputEventMouseMotion { Position = q, GlobalPosition = q }); await Wait(30); } return c.TooltipText.Length; }
                int full = c.TooltipText.Length; show.SetValue(cfg, false); int off = await Again(); show.SetValue(cfg, true); int back = await Again(); await Wait(60);
                Log($"{(off < full && back == full ? "" : "FAIL ")}save tip {shot} setting off and on: {full} then {off} then {back} characters");
            }
            string shown = All(B.GetTree().Root).OfType<Control>().Any(x => x.GetType().Name.Contains("Tooltip") && x.IsVisibleInTree()) ? "" : " (no card on screen)";
            Log($"save tip {shot} {c.Name}{shown}: " + c.TooltipText.Replace("\n", " / "));
        }
        await B.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); B.GetViewport().GetTexture().GetImage().SavePng($"{Dir}/{Tag}-{shot}.png");
    }
    // Auto-Pet at the player's cave. Loading the same morning twice must pet the beasts twice.
    static async Task Pet(Func<int, Task<bool>> load, Func<int, Task> save)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "smarter.auto_combat"); if (mod == null) return;
        var cfg = mod.GetType("SmarterAutoCombat.ModConfig")!.GetProperty("Current")!.GetValue(null)!; var find = mod.GetType("SmarterAutoCombat.AutoPet")!.GetMethod("FindPettableBeasts")!;
        var content = F<IContentCatalog>(B, "_content")!;
        int Left() => ((System.Collections.ICollection)find.Invoke(null, new object?[] { F<WorldSnapshot>(B, "_activeWorld")!, content, null })!).Count;
        var w = F<WorldSnapshot>(B, "_activeWorld")!; string? home = Xgame.Application.World.FamilyBirths.PlayerHome(w, content);
        Call(B, "AdoptWorld", w with { Characters = w.Characters.Select(c => c.PersonId == w.PlayerPersonId ? c with { LocationId = home! } : c).ToList(), Beasts = w.BeastRoster.Select(b => w.PlayerBeasts.Any(x => x.BeastId == b.BeastId) ? b with { Affinity = 50, InGarden = true, BoardedAt = home, PettedDay = 0 } : b).ToList() });
        await Wait(10); await save(5); int before = Left(); Log($"{(before == 0 ? "FAIL " : "")}save pet: {before} beasts to pet at {home}");
        cfg.GetType().GetProperty("AutoPet")!.SetValue(cfg, true);
        foreach (int round in new[] { 1, 2 }) { await load(5); int start = Left();
            // The second time a notice stays open for five seconds first.
            if (round == 2)
            {
                var router = F<ScreenRouter>(B, "_screenRouter")!; var ui = V(router.CurrentControl!, "_ui")!;
                Call(ui, "ShowDetails", "probe", "notice"); await Wait(300); int held = Left(); bool open = (bool)V(ui, "IsPopupOpen")!; Call(ui, "ClosePopup");
                Log($"{(open && held == start ? "" : "FAIL ")}save pet waits for a notice: open {open}, {held} left");
            }
            await Wait(240); int left = Left(); Log($"{(left > 0 ? "FAIL " : "")}save pet load {round}: {start} then {left} left"); }
        cfg.GetType().GetProperty("AutoPet")!.SetValue(cfg, false); await Shot("83-save-petted");
    }
    static object? V(object o, string n) => AccessTools.Field(o.GetType(), n)?.GetValue(o) ?? AccessTools.Property(o.GetType(), n)?.GetValue(o);
    static async Task<bool> Until(int frames, Func<bool> done) { for (int i = 0; i < frames; i++) { if (done()) return true; await Wait(1); } return done(); }
    // A real spar: auto-start, then a Tactical Pause order during auto-battle through the player's own keys.
    static async Task Battle(ScreenRouter router)
    {
        var cfg = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "smarter.auto_combat")?.GetType("SmarterAutoCombat.ModConfig")?.GetProperty("Current")?.GetValue(null);
        void Set(string n, bool on) { if (cfg != null) cfg.GetType().GetProperty(n)!.SetValue(cfg, on); }
        Set("AutoStartInBattle", true);
        foreach (bool feature in new[] { true, false })
        {
            Set("TacticalPauseInAuto", feature);
            Call(B, "CreateWorldForDiagnostics", 4242); router.Navigate(ScreenId.Location); await Wait(60);
            var w = F<WorldSnapshot>(B, "_activeWorld")!;
            string foe = w.Characters.First(c => c.PersonId != w.PlayerPersonId && c.IsAlive && c.AgeYears is >= 18 and < 60 && c.Realm == w.PlayerCharacter.Realm).PersonId;
            Call(B, "AdoptWorld", w with { Characters = w.Characters.Select(c => c.PersonId == foe ? c with { LocationId = w.PlayerCharacter.LocationId } : c).ToList() });
            bool started = (bool)Call(B, "StartSparForDiagnostics", foe)!; router.Navigate(ScreenId.Battle); await Wait(60);
            if (feature) await Shot("69-battle-faceoff");
            Call(router, "EnterBattle", false);
            bool fighting = await Until(2400, () => router.CurrentControl?.GetType().Name == "BattleScreen" && V(router.CurrentControl, "_phase")?.ToString() == "Fighting");
            var screen = router.CurrentControl!; Log($"battle started {started} fighting {fighting} on {screen.GetType().Name}");
            if (!fighting) { await Shot("70-battle-stuck"); Log("FAIL battle did not start"); return; }
            bool Auto() => (bool)V(screen, "_auto")!; bool Tactical() => (bool)V(screen, "_tactical")!;
            Key pauseKey = InputMap.ActionGetEvents("battle_tactical_pause").OfType<InputEventKey>().First().PhysicalKeycode;
            await Wait(5); bool auto = Auto(); await Shot(feature ? "70-battle-auto" : "75-battle-auto-off");
            Log($"{(cfg != null && !auto ? "FAIL " : "")}battle auto-start {auto}");
            await KeyPress(pauseKey); bool paused = Tactical();
            Log($"{(cfg != null && paused != feature ? "FAIL " : "")}battle feature {feature}: pause during auto {paused}");
            if (!paused || cfg == null) continue;
            await Shot("71-battle-paused");
            var world = V(V(screen, "_session")!, "World")!;
            var cells = (Array)V(screen, "_cells")!;
            for (int i = 0; i < cells.Length && V(screen, "_choice") == null; i++)
                if (cells.GetValue(i) != null && InputMap.ActionGetEvents("battle_cell_" + i).OfType<InputEventKey>().FirstOrDefault() is { } key) await KeyPress(key.PhysicalKeycode);
            await Wait(5); var choice = V(screen, "_choice"); await Shot("72-battle-selected");
            if (choice == null) { Log("FAIL battle no skill could be selected; actions " + string.Join(",", InputMap.GetActions().Where(a => a.ToString().StartsWith("battle_")))); return; }
            if ((bool)V(choice, "NeedsAim")!)
            {
                var units = (System.Collections.IEnumerable)V(V(world, "Snapshot")!, "Units")!; object target = null!;
                foreach (var u in units) if (!(bool)V(u, "IsPlayer")!) { target = u; break; }
                var at = (Vector2)Call(screen, "ProjectForDiagnostics", V(target, "Position"))! + new Vector2(0, -60);
                at = screen.GetViewport().GetFinalTransform() * ((Control)V(screen, "_stage")!).GetGlobalTransformWithCanvas() * at; Log($"battle aim at {at}");
                Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at }); await Wait(3);
                foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down }); await Wait(3); }
            }
            string want = V(V(V(screen, "_choice")!, "Skill")!, "MethodId")!.ToString()!; await Shot("73-battle-aimed");
            await KeyPress(pauseKey);
            if (Tactical()) { Log("FAIL battle order still needs an aim: " + V(screen, "_pauseNotice")); return; }
            var cast = new List<string>(); string? last = null; bool sawManual = false;
            bool back = await Until(1500, () =>
            {
                bool manual = !Auto(); sawManual |= manual;
                foreach (var u in (System.Collections.IEnumerable)V(V(world, "Snapshot")!, "Units")!) if ((bool)V(u, "IsPlayer")!) { var c = V(u, "Casting")?.ToString(); if (manual && c != null && c != last) cast.Add(c); last = c; }
                return sawManual && !manual;
            });
            bool good = back && cast.Count == 1 && cast[0].StartsWith(want);
            Log($"{(good ? "" : "FAIL ")}battle order {want}: cast while manual [{string.Join(",", cast)}], auto back {back}"); await Shot("74-battle-resumed");
        }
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
        if (names.Contains("CraftOptPlanBtn")) await Step("planner " + disc, async () =>
        {
            string Tray() => string.Join(" + ", ((List<(string ItemId, int Quantity)?>)AccessTools.Field(typeof(BuildingRoomScene), disc == "炼丹" ? "_inputs" : "_forgeInputs")!.GetValue(room)!).Select(x => x is { } v ? v.ItemId + "x" + v.Quantity : "-"));
            string was = Tray(); Buttons("CraftOptPlanBtn").First().EmitSignal(BaseButton.SignalName.Pressed); await Wait(150);
            var other = Buttons("").LastOrDefault(b => b.Text.StartsWith("省料") || b.Text.StartsWith("Economy")); other?.EmitSignal(BaseButton.SignalName.Pressed); await Wait(150);
            Log("planner " + string.Join(" | ", All(B.GetTree().Root).OfType<Label>().Where(l => l.IsVisibleInTree() && (l.Text.Contains("方案") || l.Text.StartsWith("Plan"))).Select(l => l.Text).Take(4)));
            var apply = Buttons("").FirstOrDefault(b => b.Text.Contains("替换整盘") || b.Text.StartsWith("Replace Tray")); await Shot(P + "-planner");
            if (apply == null || apply.Disabled) { Log("planner apply " + (apply == null ? "missing" : "off")); await KeyPress(Key.Escape); return; }
            // A setting changed while the window is open: the old plan must not be applied.
            var craft = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "crafting.optimizer");
            AccessTools.Method(craft.GetType("CraftingOptimizer.CraftingUiPatches"), "SettingsChanged").Invoke(null, null);
            if (GodotObject.IsInstanceValid(apply)) { apply.EmitSignal(BaseButton.SignalName.Pressed); await Wait(2); }
            Log($"{(Tray() == was ? "" : "FAIL ")}planner after a setting change: tray {(Tray() == was ? "untouched" : Tray())}"); await Shot(P + "-replan"); await Wait(150);
            apply = Buttons("").FirstOrDefault(b => b.Text.Contains("替换整盘") || b.Text.StartsWith("Replace Tray")); if (apply == null) { Log("FAIL planner did not plan again"); return; }
            apply.EmitSignal(BaseButton.SignalName.Pressed); await Wait(40); Log($"planner applied: {was} -> {Tray()}"); await Shot(P + "-applied");
            await KeyPress(Key.Escape); await Wait(10); if (!room.IsVisibleInTree()) { Call(screen, "TryOpenBuildingRoom", hits[0].Slot); await Wait(30); }
            // Hover a real material tile, then press the sourcing key. The game binds the same key to quick load.
            if (disc != "炼丹") return; // The opening story covers the later rooms and blocks the mouse.
            bool Visible(string type) => All(B.GetTree().Root).OfType<Control>().Any(c => c.GetType().Name == type && c.IsVisibleInTree());
            bool Sourcing() => (bool)AccessTools.Property(AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "crafting.optimizer").GetType("CraftingOptimizer.SourcingModal"), "IsOpen")!.GetValue(null)!;
            async Task Mouse(Vector2 p) { foreach (int step in new[] { 3, 0 }) { var q = p - new Vector2(step, 0); Input.ParseInputEvent(new InputEventMouseMotion { Position = q, GlobalPosition = q }); await Wait(40); } }
            // The game keeps a 16:9 picture and puts bars beside it on other screens.
            Vector2 size = B.GetWindow().Size; float fit = Math.Min(size.X / 1920f, size.Y / 1080f); var on = new Vector2(1386, 463) * fit + (size - new Vector2(1920, 1080) * fit) / 2;
            await Mouse(on); await Shot(P + "-hover"); Log("F9 mouse over " + B.GetViewport().GuiGetHoveredControl()?.Name + ", tooltip " + Visible("ItemTooltip")); await KeyPress(Key.F9); await Wait(20); await Shot(P + "-F9");
            Log($"{(Sourcing() && !Visible("SaveLoadPage") ? "" : "FAIL ")}F9 on an item: sourcing {Sourcing()}, quick load {Visible("SaveLoadPage")}");
            await KeyPress(Key.F9); await Wait(20); Log($"{(!Sourcing() && !Visible("SaveLoadPage") ? "" : "FAIL ")}F9 again: sourcing {Sourcing()}, quick load {Visible("SaveLoadPage")}");
            if (Sourcing()) { await KeyPress(Key.Escape); await Wait(10); }
            await Mouse(new Vector2(30, 600)); await KeyPress(Key.F9); await Wait(20);
            Log($"{(!Sourcing() && Visible("SaveLoadPage") ? "" : "FAIL ")}F9 off an item: sourcing {Sourcing()}, quick load {Visible("SaveLoadPage")}");
            await KeyPress(Key.Escape); await Wait(10); if (Visible("SaveLoadPage")) { await KeyPress(Key.Escape); await Wait(10); }
            if (!room.IsVisibleInTree()) { Call(screen, "TryOpenBuildingRoom", hits[0].Slot); await Wait(30); }
        });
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
