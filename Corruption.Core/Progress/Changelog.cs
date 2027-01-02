namespace Corruption.Core;

/// One release's notes, as players read them.
public sealed record ChangelogEntry(string Version, IReadOnlyList<string> Notes);

/// What changed in each release, shown once after an update. Add the new release at the top of Entries, with the
/// version it ships as in Corruption.csproj.
public static class Changelog
{
    public static readonly IReadOnlyList<ChangelogEntry> Entries =
    [
        new("0.4.5.4",
        [
            "Leaderboard: a new page, off until you join in Settings > Leaderboard. Joining lists this character by name and world, or by an alias you pick, with its prestige and level. Only players who are on it can see it, and you can leave whenever you like.",
            "Two boards: Levels ranks everyone by prestige and level. Ranked season starts everyone from nothing each month and counts the XP you earn as you play, without the prestige and level bonuses, so a new player climbs as fast as a veteran.",
            "Season tiers: Initiate, Acolyte, Devotee, Zealot, Archon, and Sovereign for the top 10. Each tier you reach unlocks a title.",
            "Each difficulty has its own boards, and you can search a board by name.",
            "Levels no longer stop at 100. Every level past it takes 10,000 XP, and you can prestige at 100 or any time after.",
            "Backup code: Settings > Profile & backup can keep an encrypted copy of this character's progress on the Corruption server and give you a code that brings it back on any PC, with your leaderboard entry. Nothing is stored until you create one.",
            "Players online: the top of the window shows how many players have Corruption running. For this the plugin sends a nameless ping every 10 minutes while you're logged in. Turn it off in Settings > Leaderboard.",
            "Corruption's chat messages now start with a purple [Corruption].",
            "The README's Safety and privacy section lists everything the server receives.",
        ]),
        new("0.4.5.3",
        [
            "Fixed: a partner coming inside you through Slappy & Grabby now always counts as a creampie and can get you pregnant, whatever anatomy their Corruption is set to.",
            "Your anatomy is now read from your body when it can be. The choice in Settings > Integration is only used until then.",
            "Body label: you can tick more than one, such as F and F+. Players on an older version see the first one.",
            "Growing belly: Settings > Pregnancy now tells you when your body doesn't move with a belly bone, so the belly can't show on it.",
        ]),
        new("0.4.5.2",
        [
            "Customize+ belly: a new option for the pregnancy belly in Settings > Pregnancy. Pick a Customize+ profile for each trimester and Corruption switches them as you go.",
            "Tier Visuals no longer has a look per trimester. The pregnancy belly itself is unchanged.",
            "Creampies now count every time a partner comes inside you, even while you're still full. Needs Slappy & Grabby 0.2.83 or later.",
            "A partner coming in your mouth counts as their climax.",
            "Givers: coming inside your partner is counted as a creampie given and pays you XP. Your partner doesn't need Corruption.",
            "Six new achievements and titles for creampies given, plus a daily and a weekly goal.",
            "Four new shop items for givers: Stud's Draught, Second Wind, Double Dose and Rut Tonic.",
            "New setting in Integration: \"Play my climax as a plain cum shot\", for macros that chain Slappy cum shots.",
            "Fixed: with Corruption's Moodles on, your own Moodles (such as automation) vanished after a teleport. They're now put back.",
            "This window now shows only the newest version's notes.",
        ]),
        new("0.4.5.1",
        [
            "What you show others: on your Profile, choose a body label (F, F+ or M), a role (Top, Bottom or Switch) and up to two status tags: DTF, Free Use, Ask First or Just Watching. Nothing is shown until you choose it. Change them whenever you like; they don't affect anything you earn.",
            "Nameplates: a new line shows the body label, the role and the status tags a player chose, such as \"F+ · Top · DTF\", for you and for other players with Corruption. Turn it off on the Nameplate page. {role}, {body} and {tags} put them in your own text.",
            "Pings: right-click a nearby player with Corruption and choose \"Corruption: Show interest\", use their row on Nearby, or target them and type /corr ping. Pick what you'd like (play, top, bottom, watch, be watched or cuddle) and it pops up on their screen. They can answer \"Interested too\", which pops up on yours, or dismiss it, which tells you nothing.",
            "Pings only reach players with Corruption who are synced with you and nearby. Settings > General > Pings decides who can ping you (nobody, bonded partners or anyone), lists the players you've muted, and can take the right-click entry away.",
            "Bonds: you can now have up to 5 bonds and requests, up from 3. Players on an older version only see your bonds while you have 3 or fewer.",
            "Fixed: /corr climax said there was no verified scene while a Slappy & Grabby link with a partner without Corruption was earning.",
            "Fixed: \"Start Slappy links in scenes\" could end a link you started by hand by starting its own in the other hole. Any link you have into that partner is now left alone.",
            "Growing belly: Settings > Pregnancy has a test that shows a full-term belly on you right away, so you can check it works on your body and pick the size. Only you see the test.",
        ]),
        new("0.4.5.0",
        [
            "Nurture: a confirmed pregnancy has a meter from 0 to 100, raised by cravings, scenes, belly rubs, kicks and a Check-up. The higher it is at the birth, the more Sins, lactation and traits the birth gives.",
            "Labour: when the baby is due you're told, and you start labour yourself from your Profile, the HUD or /corr labour. Push with each contraction (the Push button or /corr push) and the baby is born in about a minute. Your character lies back, a swaddled newborn comes out, and there are sounds, all of which can be turned off in Settings > Pregnancy.",
            "Don't want labour? Turn off \"Labour before a birth\" in Settings > Pregnancy and the baby is simply born when it's due, as before.",
            "More to do while pregnant: rub your belly once a day (others can too, if you allow it), feel the baby kick from day 7, buy a Check-up in the Shop to learn a trait early, and name your children. Each trimester has its own small bonus.",
            "Six new achievements with titles, and new Family tiles in your story.",
            "A Cum button appears on the HUD and Profile when climaxes are by hand and arousal reaches 100.",
            "Arousal falls five times faster after a minute of doing nothing.",
            "Acts: a new opt-in \"Count every mod in\" a Penumbra folder, so new animations there count without being ticked.",
            "Nameplates: the default text now shows prestige stars, such as \"Corrupted ♥ Lv. 40 ★2\". A ? after someone's level means it rose faster than it can be earned since you last saw them.",
            "Your save and exports are sealed, and one edited by hand isn't loaded. Exports from older versions still import until 1 April 2027; export again to get a sealed one.",
            "Depth during a Slappy & Grabby link works on more bodies.",
            "For other plugins: a new OnCreampie event (API version 3), and Born now fires when labour ends.",
        ]),
        new("0.4.4.0",
        [
            "Edging: with climaxes set to by hand, holding at 90 arousal or more in a scene builds an edge charge over five minutes, shown as a bar under arousal on the HUD. Your next climax pays up to double XP, plus 10 Sins at full charge. Drop below 90 for half a minute and it fades. Four new achievements.",
            "Group scenes: anyone with Corruption in an act right beside you joins your scene, and a group pays more for every second. A climax beside you counts, and climaxes close together are a shared moment that pays everyone in it. A new weekly goal, eight achievements and a \"Company\" section in your story.",
            "On stage: \"Go on stage\" on the HUD, or /corr stage, lets players with Corruption who watch you earn a little as your audience, for up to 30 minutes a day each. It changes nothing about your own scene.",
            "Twins: one pregnancy in ten is twins, with a bigger belly and two children at the birth. Each child takes after both parents' personalities, and your story lists every birth with the children's traits and a name you can give them. {children} puts \"Mother of 2\" or \"Father of 1\" on your nameplate.",
            "Lactation: a birth starts a week of milk that fills over eight hours, with arousal building a little faster. A climax in a scene milks you, and the Milk button on the HUD or your Profile, or /corr milk, does it any time, for a few Sins. Every day you're milked adds a day, up to two weeks. End a day full and unmilked and you ache until you are. With Slappy & Grabby a milking shows as milk and puts your hands on your chest. Turn any of it off in Settings > Pregnancy. Seven new achievements and a Moodles status.",
            "Milking each other: when someone near you has milk, a \"Milk\" button with their name appears on your HUD, and /corr milk with them targeted does the same. \"Who else can milk me\" in Settings > Pregnancy decides who may: nobody, your scene partner and bonded partners (the default), or anyone standing close.",
            "Slappy & Grabby and Cummy together: Settings > Integration now offers Both. Slappy & Grabby plays your climax and its links still count as scenes, while Cummy layers you and decides creampies. Choosing one alone works as before.",
            "Growing belly: players with Corruption now see each other's growing bellies, and the size slider goes up to 300%. A new \"Clothes follow the belly\" slider draws part of the belly from the waist so clothes clip through it less; it starts at 35%, and 0% is the rounder belly from before.",
            "Guided tour: /corr tour, or the ? menu, walks through the main window, the HUD and the settings a step at a time.",
            "Settings are sorted into tabs down the left: General, Display, Integration, Pregnancy, Tier visuals, Toys & Moodles, and Profile & backup.",
        ]),
        new("0.4.3.5",
        [
            "Visuals can be combined: each tier, each trimester and the pregnancy belly can now be one Glamourer design plus any number of Penumbra mods, all on together, each mod with its own options. In the picker, click a mod to add it and click it again to take it off. What you had chosen before is kept.",
            "Acts: \"Tick all\" and \"Untick all\" buttons next to Refresh change every mod in the list at once, as the filter narrows it. Unticking asks first, since \"Counts alone\" goes with it. Thanks to CalandraH.",
            "Acts: ticking a folder while the mods are still being read no longer lists all its mods as \"new, not yet picked\". Thanks to CalandraH.",
            "The HUD's menu button now closes the main window as well as opening it, and the ? help menu opens from a collapsed main window. Thanks to CalandraH.",
        ]),
        new("0.4.3.4",
        [
            "Cummy is back, as a choice: Settings > Integration picks Slappy & Grabby or Cummy, one or the other and never both. It starts on Slappy & Grabby; if you'd rather keep Cummy, choose it there. The one you don't choose isn't asked for anything, even when it's installed.",
            "With Cummy chosen, everything Cummy did is back: layers where a partner's climax lands, Full Body, licking a partner clean, picking a spot outside, the Cum Magnet item, creampies sent from Cummy's menu, and the Cleanup Crew, Drenched, Head to Toe and Glazed achievements. Slappy links aren't started or read then, so a Slappy link is no scene.",
            "With Slappy & Grabby chosen it works as in 0.4.3.3: Slappy shows your climaxes and creampies, Corruption decides whether a partner's climax was inside you, a Slappy link counts as a scene, and being painted counts when Slappy shows fluid appear on you. If Slappy isn't installed, Cummy no longer stands in for it: install Slappy or switch to Cummy.",
            "Titles: Cleanup Crew, Glazed, Mouthful and Both Ways have their earlier bonuses again.",
            "\"Anal creampies can get me pregnant\" (off by default) applies with either one.",
        ]),
        new("0.4.3.3",
        [
            "Corruption now needs Slappy & Grabby, and no longer uses Cummy. Slappy shows your climaxes and creampies, and Corruption decides whether a partner's climax was inside you. Without Slappy, scenes still earn but no creampie is counted, so nobody can get pregnant. To install it, add https://raw.githubusercontent.com/CandyAppleUwU/SlappyGrabby/main/repo.json in /xlsettings > Experimental > Custom Plugin Repositories.",
            "Gone with Cummy: layers on your body, Full Body, licking a partner clean, picking a spot outside for your climax, the Cum Magnet item, and creampies sent from Cummy's menu. Being painted still counts: when Slappy shows fluid appear on you in a scene with a partner, that's one for Painted and Cum Dump and for a craving, though a second load while you're still marked isn't seen until you clean up. Cleanup Crew, Drenched, Head to Toe and Glazed can't be earned any more, since Slappy doesn't say where the fluid is; if you have them you keep them. The Mouthful and Both Ways titles have new bonuses.",
            "Growing belly: once a pregnancy is confirmed, your belly now grows a little every day until the birth, with nothing to set up. It looks best on a body with a belly bone, such as Eve, Rue or YAS; other bodies get a wider waist. Corruption draws it itself, so for now only you see it. Turn it off or change its size in Settings > Pregnancy.",
            "New setting, off by default: \"Anal creampies can get me pregnant\" in Settings > Pregnancy.",
        ]),
        new("0.4.3.2",
        [
            "Slappy & Grabby: Corruption now works with it. When your climax fires, Corruption presses your Slappy heart, or its Cum button (Squirt for a pussy) when the heart isn't offered. While you're inside a scene partner, Corruption starts a Slappy link there, if they're a Slappy pair of yours and allow it.",
            "Climax effects: a new setting chooses Slappy & Grabby, Cummy or both. It starts on Slappy, and uses Cummy as before while Slappy isn't installed. With Slappy alone nothing is layered, so there's no layer XP, Full Body or Cum Magnet layer, and the picker only offers inside. Choose Both or Cummy in Settings > Climax effects to keep them.",
            "Creampies with Slappy alone: Corruption decides them itself, from a Slappy link or from your bodies, with the same XP, goals, cravings and chance of conceiving. The creampie blocks you set in Cummy don't apply then. To refuse a hole, turn it off under \"Take creampies in\" in Settings > Climax effects.",
            "Slappy links are scenes: a running Slappy link with another player counts as a scene for you while your bodies are in reach, with any emote and no ticked mod, and your partner doesn't need Corruption. Turn it off with \"Count Slappy links as scenes\" in Settings > Climax effects.",
            "Climaxes from Slappy: when a linked partner comes inside you and Slappy shows you filled, your Corruption counts their climax and the creampie, however they started it. A second load isn't seen until you push out or clean up, and loads on your body aren't read.",
            "Depth during Slappy links: the contact bar, strokes a minute and depth goals work while a link is running, whatever the pose.",
            "Pregnancy: a new setting, off by default, lets partners without Corruption get you pregnant. A partner with Corruption still needs \"can breed\" on.",
            "Marked: while Slappy shows fluid on or in you, you get a flat +9% scene XP, or your Cummy layers' bonus when that's higher.",
            "Discord: the main window's footer, the ? help popup and this window have a button to join the Discord server for updates and help.",
        ]),
        new("0.4.1.0",
        [
            "Bonds: you can now be bonded with up to 3 players at once. Each bond levels with your time together, and its quirks only apply with that partner. Your current bond keeps its level. A partner on an older version only sees your first bond, so if they're not your first, their Corruption ends the bond: they need this version too.",
        ]),
        new("0.4.0.2",
        [
            "Choose where it lands: after you climax in a scene, a picker lets you choose where on your partner, or inside them, within 10 seconds. Their own Cummy lands it, so their blocks still apply. Without a pick it lands where your bodies are, as before, and that's also what happens with a partner on an older version. Alone, you pick a place on yourself. Turn it off in Settings > Cummy.",
        ]),
        new("0.4.0.0",
        [
            "Lalafells: Corruption isn't available for them any more, as your character or anyone you play with, and that includes other races drawn as one. A character's progress is kept, can still be exported, and comes back if they change race.",
            "Contact: during a scene with a partner, the scene card shows which opening is in use, how deep and how fast, read from both bodies' bones on your own screen. Both bodies need IVCS bones; without them scenes work as before. Nothing is sent to your partner. Turn it off under Settings > Windows.",
            "Creampies: a climax during a deep thrust now counts as inside, even when the tip is far past the hole.",
            "Toys: each toy can now follow your movement with a partner instead of arousal, or whichever is stronger, with its own switch, range, response and Test button. A climax can pulse instead of holding steady. Toys now stop in combat; turn that off in Settings if you don't want it.",
            "Rhythm: a faster pace with your partner builds arousal faster, from 20 strokes a minute up to +30% at 60. Slow scenes lose nothing.",
            "Goals: two daily and two weekly goals for what you do together, once you've had a scene where Corruption could tell. New achievements, each with a title: Mouthful, Balls Deep, Jackhammer and Inseparable, and one hidden.",
            "Finish together: in a scene with a partner, press Close to tell them you're close, or ask them to finish together after 10, 20 or 30 seconds. Nothing starts until they accept, either of you can call it off, and the safeword ends it. Both need this version. The buttons are on the scene card and HUD, or use /corr close and /corr together. Turn being asked off in Settings.",
            "Quick controls, all off until you set them: keys for climax, Close, the HUD, the main window and clearing the screen, and your arousal in the server info bar. Find them in Settings.",
            "Clear screen: /corr clear hides everything Corruption draws on your own screen, for a picture, until you use it again. Scenes go on and others still see you. /corr hide is the one that hides you from other players.",
        ]),
        new("0.3.9.0",
        [
            "Safer saves: progress is now written fully to disk before it replaces the old file, so a crash or power cut mid-save can't wipe it.",
            "Daily backups: a copy of your progress is kept each day for the last 7 days. If your save is ever damaged or missing, the newest good backup loads by itself and you're told which day it's from.",
            "Export and import: Settings has a new Backup card. Export saves this character's progress to a file you choose; import loads one back, after showing you what changes. Your current progress is backed up first. A new character can import straight from the setup screen.",
        ]),
        new("0.3.8.0",
        [
            "Sins: there's more to spend them on, and things cost more. Items cost about a quarter more, and level-ups, goals and climaxing together pay a little less. The daily check-in and scene time pay the same as before.",
            "Shop titles: ten now, from 400 to 10,000 Sins. New: Sinner, Heretic (half-price rerolls), Courtesan (scene time pays ×1.4 Sins), Profane (items last longer) and Fallen Angel (cheaper Indulgences, needs a star). Unholy is the top title at 10,000. Titles you already bought are yours to keep.",
            "Indulgences: buy ranks in the shop for +2% scene XP each. Every rank costs more than the last, and prestige starts them over.",
            "Goals: reroll an unfinished daily goal from the Goals page. The first reroll each day costs 40 Sins, and each one after that costs twice as much.",
            "Absolution: going away? Buy 3 days with nothing fading for 200 Sins, up to 14 days, and decay still waits its usual time after. Only with decay on.",
            "Big Spender now needs 3,000 Sins spent. Anyone who already has it keeps it.",
        ]),
        new("0.3.7.0",
        [
            "Cummy: a partner's climax now lands on the right side of a body that's lying down or bent over, not just a standing one, so lying on your back takes it on the front.",
            "Cummy: a climax right by your mouth lands on your mouth first, so a 69 ends on the face instead of the back.",
            "Cummy: a partner whose anatomy is Not set and whose penis is hidden now aims from their vagina.",
        ]),
        new("0.3.6.9",
        [
            "Welcome: closing the welcome window with the X or Later now works. It stays closed until your next login, and \"Finish setup\" opens it again.",
        ]),
        new("0.3.6.8",
        [
            "Pregnancy: \"I can breed\" can be changed in Settings > Pregnancy while you're pregnant. \"I can carry\" shows too but stays locked until the pregnancy ends.",
        ]),
        new("0.3.6.7",
        [
            "Acts: a partner playing an act through BypassEmote now shows up as playing it, so the scene earns on your side too. Both of you need this version.",
        ]),
        new("0.3.6.6",
        [
            "Acts: BypassEmote copies are also recognised when they're on the base files other races fall back to, such as through /mandervilledance.",
        ]),
        new("0.3.6.5",
        [
            "Acts: animations played through BypassEmote now count. A picked mod's animation copied into another emote, such as /lean, is recognised as the original.",
        ]),
        new("0.3.6.4",
        [
            "Acts: \"Copy details\" is on the scene card whenever no scene is earning, so you can always send what Corruption sees, even when it finds no reason.",
        ]),
        new("0.3.6.3",
        [
            "Acts: when a picked mod's animation plays but doesn't count, the scene card now says why, and \"Copy details\" copies what to send with a bug report.",
            "The changelog now shows after an update even if a test build had marked a newer one as seen.",
        ]),
        new("0.3.6.2",
        [
            "Moodles: Corruption's statuses come back by themselves within a few seconds after a duty, or anything else that clears them. Inside a duty they stay off.",
        ]),
        new("0.3.6.1",
        [
            "Moodles: the Pregnant status now names the father, as in \"Carrying Bob Smith's child.\" Anyone who can see your Moodles can read it.",
            "Pregnancy belly: carriers can pick a Glamourer design or a Penumbra mod in Settings > Pregnancy. It goes on for the whole pregnancy once it's confirmed, and comes off at the birth. Tier visuals don't need to be on.",
            "A trimester's own visual under Tier visuals still goes on instead of the belly during that trimester, while tier visuals are on.",
            "This changelog: it shows once after each update, and /corr changelog opens it any time.",
        ]),
    ];

    /// The newest release with notes.
    public static string Latest => Entries[0].Version;

    /// The newest release's notes, unless they were the last ones seen. Only ever the newest: someone several releases
    /// behind isn't shown a wall of older notes.
    public static IReadOnlyList<ChangelogEntry> Unseen(string? lastSeen) => lastSeen == Latest ? [] : [Entries[0]];
}
