using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Corruption.Bridges;
using Corruption.Core;
using Corruption.Ipc;
using Corruption.Scene;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace Corruption.Windows;

/// The one-time setup, a step at a time: the locked profile and persona, body and pregnancy, Cummy and safety, and how
/// it shows.
/// Opens by itself for a character that hasn't finished it, and applies everything at once on Finish.
public sealed class WelcomeWindow : Window
{
    private enum Step { Welcome, Profile, Persona, Body, Safety, Display, Done }

    private static readonly string[] DifficultyNames = Enum.GetNames<Difficulty>();
    private static readonly string[] DecayNames = Enum.GetNames<DecayMode>();
    private static readonly string[] ClimaxNames = ["Automatic at 100", "By hand only"];
    private static readonly string[] AnatomyNames = ["Not set", "Penis", "Vagina", "Both"];

    private readonly Settings settings;
    private readonly SceneService scene;
    private readonly Balance balance;
    private readonly CummyBridge cummy;
    private readonly SlappyBridge slappy;
    private readonly BridgeHub bridges;
    private readonly Action openMainWindow;

    private SceneEngine? loadedFor;
    private List<Step> steps = [];
    private int index;
    private string? problem;

    // Drafts, applied on Finish.
    private int difficulty = (int)Difficulty.Normal;
    private int decay = (int)DecayMode.Normal;
    private int climax;
    private float gain = 1f;
    private int anatomy;
    private bool pregnancy;
    private bool carry = true;
    private bool breed;
    private int cycleDay = PregnancyBook.DefaultStartDay;
    private float chance = 1f;
    private static readonly string[] IntegrationNames = ["Slappy & Grabby", "Cummy", "Both"];
    private bool layered = true;
    private bool hud = true;
    private bool hudInScenes = true;
    private bool plateOwn = true;
    private bool platePartners = true;
    private bool moodles;
    private bool countOnline = true;
    private string? personality;
    private readonly List<string> traits = [];

    private static float Scale => ImGuiHelpers.GlobalScale;

    public WelcomeWindow(Settings settings, SceneService scene, Balance balance, CummyBridge cummy, SlappyBridge slappy, BridgeHub bridges, Action openMainWindow)
        : base("Welcome to Corruption###CorruptionWelcome", ImGuiWindowFlags.NoCollapse)
    {
        this.settings = settings;
        this.scene = scene;
        this.balance = balance;
        this.cummy = cummy;
        this.slappy = slappy;
        this.bridges = bridges;
        this.openMainWindow = openMainWindow;
        Size = new Vector2(560, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(480, 440), MaximumSize = new Vector2(1000, 1200) };
    }

    /// Runs every frame, open or not: opens once when a character that still needs it loads. Closing it, with the X or
    /// Later, puts it off until the next login. This can't check every frame: Dalamud calls it before OnClose, so it
    /// would reopen the window the frame after it closed.
    public override void PreOpenCheck()
    {
        if (scene.Engine is not { } engine)
        {
            loadedFor = null;
            return;
        }
        if (engine == loadedFor) return;
        loadedFor = engine;
        Load(engine);
        // A new engine for the same character, as after an import, can bring a save that no longer needs it.
        IsOpen = Welcome.IsNeeded(engine.Save);
    }

    /// From the main window or Settings: open it now, even if put off.
    public void Show()
    {
        if (scene.Engine is { } engine) Load(engine);
        IsOpen = true;
    }

    private void Load(SceneEngine engine)
    {
        var save = engine.Save;
        steps = [Step.Welcome];
        if (save.Setup is null) steps.Add(Step.Profile);
        if (Welcome.NeedsPersona(save)) steps.Add(Step.Persona);
        steps.AddRange([Step.Body, Step.Safety, Step.Display, Step.Done]);
        personality = null;
        traits.Clear();
        index = 0;
        problem = null;
        anatomy = (int)save.Anatomy;
        var p = save.Pregnancy;
        pregnancy = p.Enabled;
        carry = !p.Enabled || p.CanCarry;
        breed = p.Enabled && p.CanBreed;
        chance = (float)p.ChanceFactor;
        layered = settings.LayerOnPartnerClimax;
        hud = settings.ShowHud;
        hudInScenes = settings.HudDuringScenes;
        plateOwn = settings.PlateShowOwn;
        platePartners = settings.PlateShowPartners;
        moodles = settings.MoodlesEnabled;
        countOnline = settings.CountOnline;
    }

    public override void Draw()
    {
        using var content = Theme.Content();
        if (scene.Engine is not { } engine)
        {
            Theme.MutedText("Log in to a character to set up Corruption.");
            return;
        }
        if (engine.IsExcluded)
        {
            Theme.MutedWrapped(MainWindow.ExcludedNotice);
            return;
        }

        DrawProgress();
        var footer = ImGui.GetFrameHeightWithSpacing() + 12f * Scale;
        ImGui.BeginChild("##welcomeStep", new Vector2(0, -footer));
        switch (steps[index])
        {
            case Step.Welcome: DrawWelcome(engine); break;
            case Step.Profile: DrawProfile(); break;
            case Step.Persona: DrawPersona(); break;
            case Step.Body: DrawBody(engine); break;
            case Step.Safety: DrawSafety(); break;
            case Step.Display: DrawDisplay(); break;
            default: DrawDone(engine); break;
        }
        ImGui.EndChild();
        DrawFooter(engine);
    }

    /// One dot per step, the current one filled.
    private void DrawProgress()
    {
        var dl = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var radius = 5f * Scale;
        var gap = 20f * Scale;
        for (var i = 0; i < steps.Count; i++)
        {
            var at = start + new Vector2(radius + i * gap, radius + 2 * Scale);
            var color = i < index ? Theme.Violet : i == index ? Theme.Pink : Theme.Faint;
            dl.AddCircleFilled(at, i == index ? radius + 1.5f * Scale : radius, ImGui.GetColorU32(color), 16);
        }
        ImGui.Dummy(new Vector2(steps.Count * gap, radius * 2 + 8 * Scale));
    }

    private void DrawFooter(SceneEngine engine)
    {
        ImGuiHelpers.ScaledDummy(4f);
        if (problem is { } text) ImGui.TextColored(Theme.Warning, text);
        if (index > 0 && ImGui.Button("Back")) Move(-1);
        if (index == 0)
        {
            if (ImGui.Button("Later")) IsOpen = false;
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Closes this until your next login. Scenes can't earn until your profile is set up.");
        }

        var last = index == steps.Count - 1;
        var label = last ? "Finish" : "Next";
        Theme.AlignRight(Theme.IconButtonWidth(last ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight, label));
        if (Theme.PrimaryButton(last ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowRight, label))
        {
            if (!last) Move(1);
            else Finish(engine);
        }
    }

    private void Move(int by)
    {
        problem = null;
        if (by > 0 && steps[index] == Step.Body && pregnancy && !carry && !breed)
        {
            problem = "Choose at least one pregnancy role, or leave pregnancy off.";
            return;
        }
        if (by > 0 && steps[index] == Step.Persona && personality is null)
        {
            problem = "Pick a personality.";
            return;
        }
        index = Math.Clamp(index + by, 0, steps.Count - 1);
    }

    private void Finish(SceneEngine engine)
    {
        var setup = engine.Save.Setup is null
            ? new ProfileSetup
            {
                Difficulty = (Difficulty)difficulty,
                Decay = (DecayMode)decay,
                AutoClimax = climax == 0,
                ArousalGain = Math.Round(gain, 2),
            }
            : null;
        var persona = steps.Contains(Step.Persona) ? new PersonaChoice(personality, traits.ToList()) : null;
        var choices = new WelcomeChoices(setup, (Anatomy)anatomy, new PregnancyChoice(pregnancy, carry, breed, cycleDay, chance), persona);
        if (engine.CompleteWelcome(choices, DateTime.UtcNow) is { } refusal)
        {
            problem = refusal;
            return;
        }

        settings.LayerOnPartnerClimax = layered;
        settings.ShowHud = hud;
        settings.HudDuringScenes = hudInScenes;
        settings.PlateShowOwn = plateOwn;
        settings.PlateShowPartners = platePartners;
        settings.CountOnline = countOnline;
        settings.Save();
        bridges.SetMoodlesEnabled(moodles);
        IsOpen = false;
        openMainWindow();
    }

    // ── Steps ────────────────────────────────────────────────────────────────

    private void DrawWelcome(SceneEngine engine)
    {
        Theme.CardBox("hello", () =>
        {
            ImGui.SetWindowFontScale(1.3f);
            ImGui.TextColored(Theme.PinkSoft, engine.Save.Setup is null ? "Welcome to Corruption" : "A few new things to set up");
            ImGui.SetWindowFontScale(1f);
            Theme.MutedWrapped(engine.Save.Setup is null
                ? "Two players with Corruption earn XP and arousal while each plays an animation from mods they picked, standing close together. Levels take you through corruption tiers, Slappy & Grabby or Cummy shows your climaxes, and your progress stays on your own PC unless you join the leaderboard."
                : Welcome.NeedsPersona(engine.Save)
                    ? "Your profile is set up. Since then Corruption has gained personalities and traits: pick yours once, and it's locked with the rest of your profile. This takes a minute."
                    : "Your profile is set up. Since then Corruption has gained anatomy, pregnancy and a few display choices. This takes a minute.");
        }, stripe: Theme.Pink);

        Theme.CardBox("consent", () =>
        {
            Theme.Heading(FontAwesomeIcon.HandPaper, "Before you start");
            Bullet("18+ only.");
            Bullet("Being in an animation next to someone with Corruption is the opt-in. There's no request to accept.");
            Bullet($"The safeword ({SafewordName()}) or /corr pause stops your XP, arousal, toys and climaxes at once.");
            Bullet("Hide me, in the Nearby tab or /corr hide, stops other players seeing that you have Corruption.");
        });
    }

    private void DrawProfile()
    {
        Theme.CardBox("lockNote", () =>
        {
            Theme.Icon(FontAwesomeIcon.Lock, Theme.Warning);
            ImGui.SameLine();
            ImGui.TextColored(Theme.Warning, "Difficulty and decay are locked once you finish, until you reset your profile.");
            Theme.MutedWrapped("Climax and arousal gain can be changed any time later, on the Profile page.");
        });
        Theme.CardBox("difficulty", () =>
        {
            Theme.Heading(FontAwesomeIcon.Fire, "Difficulty");
            Theme.Choice("difficulty", DifficultyNames, ref difficulty);
            Theme.MutedText(ProfileSetup.Describe((Difficulty)difficulty));
        });
        Theme.CardBox("decay", () =>
        {
            Theme.Heading(FontAwesomeIcon.HourglassHalf, "Decay");
            Theme.Choice("decay", DecayNames, ref decay);
            Theme.MutedText(ProfileSetup.Describe((DecayMode)decay));
            Theme.MutedText("Fading never drops you below the start of your current tier.");
        });
        Theme.CardBox("climax", () =>
        {
            Theme.Heading(FontAwesomeIcon.Heart, "Climax");
            Theme.Choice("climax", ClimaxNames, ref climax);
            Theme.MutedText(climax == 0 ? "You climax when arousal reaches 100, or earlier with /corr climax. This never builds an edge charge." : "Only /corr climax does it, from 70 arousal. Arousal holds at 100 until you do, and holding at 90 or more builds an edge charge that makes the climax pay more.");
        });
        Theme.CardBox("gain", () =>
        {
            Theme.Heading(FontAwesomeIcon.Bolt, "Arousal gain");
            ImGui.SetNextItemWidth(220 * Scale);
            ImGui.SliderFloat("##gain", ref gain, (float)ProfileSetup.MinArousalGain, (float)ProfileSetup.MaxArousalGain, "%.2fx");
            Theme.MutedText($"About {100 / (balance.ArousalPerTick * gain) * balance.TickSeconds / 60:0.#} minutes to climax in a quiet scene.");
        });
    }

    /// One personality and up to two traits, each with what it gives and what it costs.
    private void DrawPersona()
    {
        Theme.CardBox("personaLock", () =>
        {
            Theme.Icon(FontAwesomeIcon.Lock, Theme.Warning);
            ImGui.SameLine();
            ImGui.TextColored(Theme.Warning, "Your personality and traits are locked once you finish, until you reset your profile.");
            Theme.MutedWrapped("Each one gives something and costs something. Easygoing does neither, if you'd rather play plain.");
        });
        Theme.CardBox("personalities", () =>
        {
            Theme.Heading(FontAwesomeIcon.TheaterMasks, "Personality: pick one");
            foreach (var p in PersonaCatalog.Personalities)
            {
                if (ImGui.RadioButton($"{p.Name}##p{p.Id}", personality == p.Id)) personality = p.Id;
                DrawEffects(p);
            }
        });
        Theme.CardBox("traits", () =>
        {
            Theme.Heading(FontAwesomeIcon.Star, $"Traits: up to {PersonaCatalog.MaxTraits} ({traits.Count} picked)");
            foreach (var t in PersonaCatalog.Traits)
            {
                var on = traits.Contains(t.Id);
                var full = !on && traits.Count >= PersonaCatalog.MaxTraits;
                if (full) ImGui.BeginDisabled();
                if (ImGui.Checkbox($"{t.Name}##t{t.Id}", ref on))
                {
                    if (on) traits.Add(t.Id);
                    else traits.Remove(t.Id);
                }
                if (full) ImGui.EndDisabled();
                if (t.Role != ItemRole.Anyone)
                {
                    ImGui.SameLine();
                    Theme.MutedText(t.Role == ItemRole.Carry ? "(needs pregnancy as a carrier)" : "(needs pregnancy as a breeder)");
                }
                DrawEffects(t);
            }
        });
    }

    /// The upside in green and the downside in amber, under a choice.
    private static void DrawEffects(PersonaDef persona)
    {
        ImGui.Indent();
        if (persona.Upside.Length == 0) Theme.MutedText("No bonus and no drawback");
        else
        {
            ImGui.TextColored(Theme.Good, $"+ {persona.Upside}");
            ImGui.TextColored(Theme.Warning, $"- {persona.Downside}");
        }
        ImGui.Unindent();
    }

    private void DrawBody(SceneEngine engine)
    {
        Theme.CardBox("anatomy", () =>
        {
            Theme.Heading(FontAwesomeIcon.User, "Your anatomy");
            Theme.Choice("anatomy", AnatomyNames, ref anatomy);
            Theme.MutedWrapped("When you climax, partners' clients aim from here: your penis tip or your vagina. Both shoots from the penis. Not set guesses from your skeleton's bones.");
        });

        Theme.CardBox("pregnancy", () =>
        {
            Theme.Heading(FontAwesomeIcon.Seedling, "Pregnancy");
            ImGui.Checkbox("Turn on pregnancy", ref pregnancy);
            Theme.MutedWrapped("A 7-day cycle, conception from a breeder's cum shot at the groin, a 14-day pregnancy with cravings and a baby that grows on your profile, then a birth. Turn it on or off any time in Settings.");
            if (!pregnancy) return;

            var pregnant = PregnancyBook.IsConfirmed(engine.Save.Pregnancy);
            if (pregnant) ImGui.BeginDisabled();
            ImGui.Checkbox("I can carry", ref carry);
            ImGui.SameLine();
            ImGui.Checkbox("I can breed", ref breed);
            if (pregnant)
            {
                ImGui.EndDisabled();
                Theme.MutedText("You're pregnant, so your roles stay as they are until the birth.");
            }
            if (carry && !engine.Save.Pregnancy.Enabled)
            {
                ImGui.SetNextItemWidth(160 * Scale);
                ImGui.SliderInt("Today's cycle day", ref cycleDay, 1, CycleClock.Length);
                ImGui.SameLine();
                Theme.MutedText(CycleClock.PhaseOf(cycleDay).Phase.ToString());
            }
            if (carry)
            {
                ImGui.SetNextItemWidth(200 * Scale);
                ImGui.SliderFloat("Conception chance", ref chance, (float)PregnancyBook.MinChanceFactor, (float)PregnancyBook.MaxChanceFactor, "×%.2f",
                    ImGuiSliderFlags.Logarithmic);
                Theme.MutedText($"×1 is normal: up to {CycleClock.PhaseOf(5).ConceptionChance:P0} on ovulation day.");
            }
        });
    }

    private void DrawSafety()
    {
        Theme.CardBox("integration", () =>
        {
            Theme.Heading(FontAwesomeIcon.Heart, "Integration");
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Corruption works with");
            ImGui.SameLine();
            var effect = (int)settings.ClimaxEffect;
            if (Theme.Choice("welcomeEffect", IntegrationNames, ref effect))
            {
                settings.ClimaxEffect = (ClimaxEffect)effect;
                settings.Save();
            }
            if (settings.ClimaxEffect != ClimaxEffect.Slappy)
            {
                ImGui.Checkbox("Get layered when a partner climaxes", ref layered);
                Theme.MutedWrapped("Your own Cummy layers the part of you nearest your partner's genitals when their climax counts. No pairing is needed, and the parts you block in Cummy are skipped. Pregnancy needs this on. With Cummy's plugin API 5 you can also lick a partner clean after you climax.");
                ImGui.TextColored(cummy.CanLayerSelf ? Theme.Good : Theme.Warning, $"Cummy: {cummy.Status}");
            }
            if (settings.ClimaxEffect != ClimaxEffect.Cummy)
            {
                Theme.MutedWrapped("Slappy & Grabby shows your climaxes and creampies, so Corruption needs it for those and for pregnancy. Corruption decides whether a partner's climax was inside you; which holes take it is in Settings > Integration.");
                ImGui.TextColored(slappy.IsAvailable ? Theme.Good : Theme.Warning, $"Slappy & Grabby: {slappy.Status}");
                SlappyNotice.Draw(slappy, settings, "welcome");
            }
            Theme.MutedWrapped("One, the other, or both together. You can change it any time in Settings > Integration.");
        });
        Theme.CardBox("safeword", () =>
        {
            Theme.Heading(FontAwesomeIcon.HandPaper, "Safeword");
            ImGui.TextUnformatted($"{SafewordName()}, or /corr pause");
            Theme.MutedWrapped("Stops scene XP, arousal, climaxes and toys at once, and shows nearby players you've paused. /corr resume continues. Change the key in Settings.");
        });
        Theme.CardBox("hide", () =>
        {
            Theme.Heading(FontAwesomeIcon.EyeSlash, "Privacy");
            Theme.MutedWrapped("Only players with Corruption who are synced with you through Lightless or similar see your level, arousal and pregnancy. Hide me, in Nearby, hides you from them too, and scenes can't earn while you're hidden.");
        });
        Theme.CardBox("online", () =>
        {
            Theme.Heading(FontAwesomeIcon.Globe, "Online");
            ImGui.Checkbox("Count me in the number of players online", ref countOnline);
            Theme.MutedWrapped("While you're logged in, the plugin tells the Corruption server every 10 minutes that a player is here, and shows you how many are. "
                + "It sends a random number that changes each time the plugin loads: no name, world, character or progress. Nothing is sent before you finish this setup.");
            Theme.MutedWrapped("The leaderboard is separate and off until you join it, in Settings under Leaderboard. Only then is this character's name or alias, prestige and level sent.");
        });
    }

    private void DrawDisplay()
    {
        Theme.CardBox("display", () =>
        {
            Theme.Heading(FontAwesomeIcon.Eye, "How it shows");
            ImGui.Checkbox("Show the HUD", ref hud);
            ImGui.SameLine();
            ImGui.Checkbox("Always during scenes", ref hudInScenes);
            Theme.MutedText("A small window with your level, arousal and scene. /corr hud toggles it.");
            ImGui.Checkbox("Text above my nameplate", ref plateOwn);
            ImGui.SameLine();
            ImGui.Checkbox("Above other players' nameplates", ref platePartners);
            Theme.MutedText("Your tier, level and arousal. Only synced Corruption players see it.");
            ImGui.Checkbox("Show my state as Moodles statuses", ref moodles);
            Theme.MutedWrapped("Aroused, Marked, Pregnant and more, visible to synced players with Moodles. Needs Moodles' \"Allow other plugins\" setting.");
        });
        Theme.MutedWrapped("Tier visuals, toys through Intiface and the rest are in Settings, under Bridges.");
    }

    private void DrawDone(SceneEngine engine)
    {
        Theme.CardBox("summary", () =>
        {
            Theme.Heading(FontAwesomeIcon.Check, "Ready");
            if (engine.Save.Setup is null)
            {
                Line("Difficulty", ((Difficulty)difficulty).ToString());
                Line("Decay", ((DecayMode)decay).ToString());
                Line("Climax", ClimaxNames[climax]);
                Line("Arousal gain", $"{gain:0.##}x");
            }
            if (steps.Contains(Step.Persona))
            {
                Line("Personality", PersonaCatalog.FindPersonality(personality)?.Name ?? "Not picked");
                Line("Traits", traits.Count == 0 ? "None" : string.Join(", ", traits.Select(id => PersonaCatalog.FindTrait(id)?.Name ?? id)));
            }
            Line("Anatomy", AnatomyNames[anatomy]);
            Line("Pregnancy", !pregnancy ? "Off" : carry && breed ? "Can carry and breed" : carry ? "Can carry" : "Can breed");
            Line("Integration", settings.ClimaxEffect switch
            {
                ClimaxEffect.Cummy => layered ? "Cummy, layered by partners" : "Cummy, not layered by partners",
                ClimaxEffect.Both => layered ? "Slappy & Grabby and Cummy, layered by partners" : "Slappy & Grabby and Cummy, not layered by partners",
                _ => "Slappy & Grabby",
            });
            Line("HUD and nameplate", $"{(hud ? "HUD" : "No HUD")}, {(plateOwn ? "your text on" : "your text off")}");
            Line("Moodles", moodles ? "On" : "Off");
            Line("Online count", countOnline ? "Counted" : "Not counted, nothing sent");
        }, stripe: Theme.Good);
        Theme.MutedWrapped("Next: tick the folders and mods that count in the Acts tab, then play an animation next to someone with Corruption.");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static void Bullet(string text)
    {
        Theme.Icon(FontAwesomeIcon.Heart, Theme.PinkSoft);
        ImGui.SameLine();
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private static void Line(string label, string value)
    {
        Theme.MutedText(label);
        ImGui.SameLine(170 * Scale);
        ImGui.TextUnformatted(value);
    }

    private string SafewordName()
    {
        var parts = new List<string>();
        if (settings.SafewordCtrl) parts.Add("Ctrl");
        if (settings.SafewordShift) parts.Add("Shift");
        if (settings.SafewordAlt) parts.Add("Alt");
        parts.Add(settings.SafewordKey.ToString());
        return string.Join("+", parts);
    }
}
