using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using DreamPoeBot.Common;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Bot.Pathfinding;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.Objects;
using DreamPoeBot.Loki.RemoteMemoryObjects;
using log4net;
using Message = DreamPoeBot.Loki.Bot.Message;

namespace ForbiddenRitesSuite.SquirechairRoutine
{
    /// <summary>
    /// Dedicated IRoutine for Ruetoo's PoE2 1.0 Squirechair Autobomber (Duelist).
    /// Completely separate from ForbiddenRitesRoutine (Witch ED/Contagion).
    /// Stages: Leveling 1-40 (Bloodied Blade / Charged Slash) -> 41-55 (Eviscerate) ->
    /// 56+ (Summon Squire + Holyflame Link + Banners + Engage/Freezing Mark boss burst).
    /// </summary>
    public sealed class SquirechairRoutine : IRoutine
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private readonly Stopwatch _engageCd = new Stopwatch();
        private readonly Stopwatch _freezingMarkCd = new Stopwatch();
        private readonly Stopwatch _bannerCd = new Stopwatch();
        private readonly Stopwatch _bannerReadySw = Stopwatch.StartNew();
        private readonly Stopwatch _linkCd = new Stopwatch();
        private readonly Stopwatch _squireCd = new Stopwatch();
        private readonly Stopwatch _tornadoCd = new Stopwatch();
        private readonly Stopwatch _frostBombCd = new Stopwatch();
        private readonly Stopwatch _dodgeCd = new Stopwatch();
        private readonly Stopwatch _raiseShieldCd = new Stopwatch();
        private readonly Stopwatch _kiteCd = new Stopwatch();
        private readonly Stopwatch _moveLogCd = new Stopwatch();
        private readonly Dictionary<string, Stopwatch> _perSkillLogCds = new Dictionary<string, Stopwatch>(StringComparer.OrdinalIgnoreCase);
        private readonly Stopwatch _squireTargetStallSw = new Stopwatch();
        private readonly Stopwatch _pendingBannerSwapSw = new Stopwatch();
        private int _squireLastTargetId;
        private bool _pendingSnapBackToWs2;
        private bool _pendingBannerPlaceOnWs1;
        private uint _lastBannerAreaHash;
        private UserControl _gui;

        private static readonly string[] IgnoredDaemonSubstrings =
        {
            "LeagueAffliction/DoodadDaemons/",
            "Monsters/InvisibleFire/",
            "LeagueRitual/",
            "OfferingSpike",
            "CaptainRothBossCannon",
            "Azmerian",
            "SpiritOfTheOwl",
            "OwlSpirit",
            "AbyssFish",
            "Abyss_Fish",
            "NecromancerOrb",
            "/attachments",
            "VaalBowlingBallSpawned",
            "VaalHumanoidCannonLightningSkitterMine"
        };

        public string Name => "SquirechairRoutine";
        public string Description => "Dedicated Duelist Squirechair Autobomber routine (1-40 Blade/Slash -> 41-55 Eviscerate -> 56+ Summon Squire + Banners + Engage/Freezing Mark).";
        public string Author => "Antigravity";
        public string Version => "1.0.0";
        public JsonSettings Settings => null;
        public UserControl Control => _gui ??= BuildGui();

        private UserControl BuildGui()
        {
            var tb = new TextBlock
            {
                Text = "SquirechairRoutine (v1.0.0) — Dedicated PoE2 1.0 Duelist Squirechair Autobomber.\n" +
                       "• Lv 1-40: Engage (rare/unique) → Freezing Mark → Charged Slash (AoE) → Bloodied Blade\n" +
                       "• Lv 41-55: Engage → Eviscerate → Freezing Mark\n" +
                       "• Lv 56+: Summon Squire + Holyflame Link + War Banner + Engage/Freezing Mark (boss burst) + Tornado / Frost Bomb\n" +
                       "Completely separate from ForbiddenRitesRoutine (Witch).",
                Margin = new System.Windows.Thickness(12),
                TextWrapping = System.Windows.TextWrapping.Wrap
            };
            return new UserControl { Content = tb };
        }

        public void Initialize()
        {
            Log.Info("[SquirechairRoutine] Initialized.");
        }

        public void Deinitialize()
        {
            _gui = null;
        }

        public void Start()
        {
            _engageCd.Reset();
            _freezingMarkCd.Reset();
            _bannerCd.Reset();
            _linkCd.Reset();
            _squireCd.Reset();
            _tornadoCd.Reset();
            _frostBombCd.Reset();
            _dodgeCd.Reset();
            _kiteCd.Reset();
            _moveLogCd.Reset();
            _perSkillLogCds.Clear();
            _pendingBannerSwapSw.Reset();
            _squireTargetStallSw.Reset();
            _squireLastTargetId = 0;
            _pendingSnapBackToWs2 = false;
            _pendingBannerPlaceOnWs1 = false;
            _lastBannerAreaHash = 0;
            _bannerReadySw.Restart();
            Log.Info("[SquirechairRoutine] Started.");
        }

        public void Tick() { }

        public void Stop()
        {
            Log.Info("[SquirechairRoutine] Stopped.");
        }

        public MessageResult Message(Message message) => MessageResult.Unprocessed;

        public async Task<LogicResult> Logic(Logic logic)
        {
            if (logic == null || logic.Id != "hook_combat")
                return LogicResult.Unprovided;

            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return LogicResult.Unprovided;

            if (LokiPoe.CurrentWorldArea == null || LokiPoe.CurrentWorldArea.IsTown || LokiPoe.CurrentWorldArea.IsHideoutArea)
                return LogicResult.Unprovided;

            // Reset Glory fill timer on map transition so we don't do futile WS2 -> WS1 probes right after leaving Hideout.
            try
            {
                uint curAreaHash = LokiPoe.LocalData.AreaHash;
                if (curAreaHash != 0 && curAreaHash != _lastBannerAreaHash)
                {
                    _lastBannerAreaHash = curAreaHash;
                    _bannerReadySw.Restart();
                    _pendingBannerPlaceOnWs1 = false;
                }
            }
            catch { }

            int level = Math.Max(1, LokiPoe.Me.Level);
            bool useSquireStage = level >= 56 && (HasSkillAnywhere("Summon Squire") || HasFriendlySquire());
            int curWeaponSet = 2;
            try { curWeaponSet = LokiPoe.InstanceInfo.WeaponSet; } catch { }

            // 0. WS2 Spirit-Aura Lock (runs even when hostiles.Count == 0 so mule can never strand on WS1 after a pack dies mid-swap!).
            if (_pendingBannerPlaceOnWs1 && useSquireStage)
            {
                if (curWeaponSet != 1)
                {
                    if (_pendingBannerSwapSw.IsRunning && _pendingBannerSwapSw.ElapsedMilliseconds < 650)
                    {
                        await Coroutine.Sleep(100);
                        return LogicResult.Provided;
                    }
                    Log.WarnFormat("[SquirechairRoutine] War Banner swap WS2 -> WS1 aborted after {0}ms (still WS{1}) — returning to WS2.",
                        _pendingBannerSwapSw.ElapsedMilliseconds, curWeaponSet);
                    _pendingBannerPlaceOnWs1 = false;
                    _pendingBannerSwapSw.Reset();
                    _pendingSnapBackToWs2 = true;
                }
                else
                {
                    _pendingBannerPlaceOnWs1 = false;
                    _pendingBannerSwapSw.Reset();
                    _pendingSnapBackToWs2 = true;
                    if (SkillBarHasSkill("War Banner"))
                    {
                        var wbSkill = GetSkillByName("War Banner");
                        if (wbSkill != null && wbSkill.CanUse())
                        {
                            var (baseDep, baseBan, baseRune) = CountBannerObjects();
                            if (TryUseSkillByName(new[] { "War Banner" }, LokiPoe.Me.Position))
                            {
                                _bannerCd.Restart();
                                var (deployed, objSummary, waitedMs) = await WaitAndVerifyBannerPlacementAsync(900, baseDep, baseBan, baseRune);
                                if (deployed)
                                {
                                    _bannerReadySw.Restart();
                                    Log.InfoFormat("[SquirechairRoutine] Verified War Banner placed on WS1 ({0}, wait={1}ms) — snapping back to WS2.", objSummary, waitedMs);
                                }
                                else
                                {
                                    Log.WarnFormat("[SquirechairRoutine] War Banner cast dispatched on WS1 but NOT confirmed ({0}, wait={1}ms) — returning to WS2.", objSummary, waitedMs);
                                }
                                return LogicResult.Provided;
                            }
                        }
                        Log.Debug("[SquirechairRoutine] War Banner not ready on WS1 (Glory still charging) — returning to WS2.");
                    }
                }
            }

            var hostiles = GetValidHostiles(65f);
            bool needWs2Return = _pendingSnapBackToWs2 ||
                                 (useSquireStage && curWeaponSet == 1 && (!_engageCd.IsRunning || _engageCd.ElapsedMilliseconds >= 1200));
            if (needWs2Return)
            {
                _pendingSnapBackToWs2 = false;
                var fmTarget = hostiles
                    .OrderByDescending(m => m.Rarity == Rarity.Unique ? 3 : m.Rarity == Rarity.Rare ? 2 : m.Rarity == Rarity.Magic ? 1 : 0)
                    .ThenBy(m => m.Distance)
                    .FirstOrDefault();
                if (fmTarget != null && TryUseSkillByName(new[] { "Freezing Mark" }, fmTarget.Position))
                {
                    _freezingMarkCd.Restart();
                    await Coroutine.Sleep(250);
                    return LogicResult.Provided;
                }
                if (useSquireStage && curWeaponSet == 1)
                {
                    LokiPoe.Input.SimulateKeyEvent(System.Windows.Forms.Keys.X, true, false, false);
                    Log.Info("[SquirechairRoutine] Snapping WS1 -> WS2 (Keys.X) to keep Chronal Sceptre (258+ Spirit) active.");
                    await Coroutine.Sleep(260);
                    return LogicResult.Provided;
                }
            }

            if (hostiles.Count == 0)
                return LogicResult.Unprovided;

            var target = hostiles
                .OrderByDescending(m => m.Rarity == Rarity.Unique ? 3 : m.Rarity == Rarity.Rare ? 2 : m.Rarity == Rarity.Magic ? 1 : 0)
                .ThenBy(m => m.Distance)
                .FirstOrDefault();

            if (target == null)
                return LogicResult.Unprovided;

            bool isRareOrUnique = target.Rarity == Rarity.Rare || target.Rarity == Rarity.Unique;
            float dist = target.Distance;
            int closeHostiles = hostiles.Count(m => m.Distance <= 45f);

            // 0b. Emergency Raise Shield block when critically low (< 50% HP) and cornered (close threat or surrounded) on WS2.
            if (useSquireStage &&
                LokiPoe.Me.HealthPercent < 50f &&
                (dist <= 24f || closeHostiles >= 2) &&
                (!_raiseShieldCd.IsRunning || _raiseShieldCd.ElapsedMilliseconds >= 3500) &&
                SkillBarHasSkill("Raise Shield"))
            {
                _raiseShieldCd.Restart();
                int shieldSlot = GetSkillSlotByName(new[] { "Raise Shield" });
                if (shieldSlot > 0 && LokiPoe.ProcessHookManager.IsEnabled)
                {
                    var res = LokiPoe.InGameState.SkillBarHud.BeginUseAt(shieldSlot, false, target.Position);
                    Log.InfoFormat("[SquirechairRoutine] Emergency Raise Shield (HP={0:F0}%, dist={1:F1}f, close={2}, result={3}).",
                        LokiPoe.Me.HealthPercent, dist, closeHostiles, res);
                    if (res == LokiPoe.InGameState.UseResult.None)
                    {
                        try { await Coroutine.Sleep(450); }
                        finally { LokiPoe.ProcessHookManager.ClearAllKeyStates(); }
                        return LogicResult.Provided;
                    }
                }
            }

            // 0c. Low-HP disengage FIRST (never stand still for 700-780ms casts while dying at <75% HP!)
            if (LokiPoe.Me.HealthPercent < 75f && dist < 38f &&
                (!_dodgeCd.IsRunning || _dodgeCd.ElapsedMilliseconds >= 1600) &&
                PlayerMoverManager.Current != null)
            {
                _dodgeCd.Restart();
                var myPos = LokiPoe.Me.Position;
                int dx = myPos.X - target.Position.X;
                int dy = myPos.Y - target.Position.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len > 0.1f)
                {
                    var retreat = new Vector2i(
                        myPos.X + (int)(dx / len * 36f),
                        myPos.Y + (int)(dy / len * 36f));
                    PlayerMoverManager.Current.MoveTowards(retreat);
                    Log.InfoFormat("[SquirechairRoutine] Low HP ({0:F0}%) — disengaging from '{1}' ({2:F1}f).",
                        LokiPoe.Me.HealthPercent, target.Name, dist);
                    await Coroutine.Sleep(150);
                    return LogicResult.Provided;
                }
            }

            bool hpSafeForCast = LokiPoe.Me.HealthPercent >= 60f;

            // 1. Level 56+ Squire upkeep (Summon Squire + Holyflame Link) — Summon Squire may be unbound (Slot == -1)
            if (useSquireStage)
            {
                if ((!_squireCd.IsRunning || _squireCd.ElapsedMilliseconds >= 8000) &&
                    !HasFriendlySquire() &&
                    SkillBarHasSkill("Summon Squire") &&
                    TryUseSkillByName(new[] { "Summon Squire" }, LokiPoe.Me.Position))
                {
                    _squireCd.Restart();
                    await Coroutine.Sleep(150);
                    return LogicResult.Provided;
                }

                if (hpSafeForCast &&
                    (!_linkCd.IsRunning || _linkCd.ElapsedMilliseconds >= 8000) &&
                    !PlayerHasAura("flame_link_source") && !PlayerHasAura("holyflame_link"))
                {
                    var squire = FindFriendlySquire();
                    if (squire != null && squire.Distance <= 45f &&
                        TryUseSkillByName(new[] { "Holyflame Link" }, squire.Position))
                    {
                        _linkCd.Restart();
                        await Coroutine.Sleep(150);
                        return LogicResult.Provided;
                    }
                }

                // War Banner (WS1-only, passive Glory fill via Lead the Crusade + Daresso's Passion).
                // Track exact Glory fill interval from skill stats (fallback 28s) + check CanUse/NumberDeployed before swapping WS2 -> WS1 -> place -> WS2.
                if (hpSafeForCast &&
                    LokiPoe.Me.HealthPercent >= 70f &&
                    (isRareOrUnique || closeHostiles >= 2) &&
                    SkillBarHasSkill("War Banner") &&
                    (!_bannerCd.IsRunning || _bannerCd.ElapsedMilliseconds >= 6000))
                {
                    var wbSkill = GetSkillByName("War Banner");
                    int fillMs = EstimateBannerGloryFillMs(wbSkill);
                    bool bannerDeployed = wbSkill != null && wbSkill.NumberDeployed > 0;
                    bool gloryReady = (wbSkill != null && wbSkill.CanUse()) || _bannerReadySw.ElapsedMilliseconds >= fillMs;
                    if (!bannerDeployed && gloryReady)
                    {
                        _bannerCd.Restart();
                        if (curWeaponSet == 1)
                        {
                            var (baseDep, baseBan, baseRune) = CountBannerObjects();
                            if (wbSkill != null && wbSkill.CanUse() && TryUseSkillByName(new[] { "War Banner" }, LokiPoe.Me.Position))
                            {
                                _pendingSnapBackToWs2 = true;
                                var (deployed, objSummary, waitedMs) = await WaitAndVerifyBannerPlacementAsync(900, baseDep, baseBan, baseRune);
                                if (deployed)
                                {
                                    _bannerReadySw.Restart();
                                    Log.InfoFormat("[SquirechairRoutine] Verified War Banner placed on WS1 ({0}, wait={1}ms) — snapping back to WS2.", objSummary, waitedMs);
                                }
                                else
                                {
                                    Log.WarnFormat("[SquirechairRoutine] War Banner cast dispatched on WS1 but NOT confirmed ({0}, wait={1}ms) — returning to WS2.", objSummary, waitedMs);
                                }
                                return LogicResult.Provided;
                            }
                        }
                        else
                        {
                            await Coroutines.FinishCurrentAction(false);
                            for (int w = 0; w < 3 && LokiPoe.IsInGame && LokiPoe.Me != null && LokiPoe.Me.HasCurrentAction; w++)
                                await Coroutine.Sleep(50);

                            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                                return LogicResult.Unprovided;

                            _pendingBannerPlaceOnWs1 = true;
                            _pendingBannerSwapSw.Restart();
                            _pendingSnapBackToWs2 = true;
                            LokiPoe.Input.SimulateKeyEvent(System.Windows.Forms.Keys.X, true, false, false);
                            Log.InfoFormat("[SquirechairRoutine] War Banner Glory window ready ({0:F1}s >= {1:F1}s) — swapping WS2 -> WS1 to place.",
                                _bannerReadySw.ElapsedMilliseconds / 1000.0, fillMs / 1000.0);
                            await Coroutine.Sleep(320);
                            return LogicResult.Provided;
                        }
                    }
                }
            }

            // 2. Boss / Rare opener: Engage (native Set 1 dual Greentusk, 393ms) -> immediate Freezing Mark (Set 2 Chronal Sceptre, 500ms)
            bool engageReadyForRare = isRareOrUnique &&
                                      LokiPoe.Me.HealthPercent >= 85f &&
                                      (!_engageCd.IsRunning || _engageCd.ElapsedMilliseconds >= 4000);
            if (engageReadyForRare && dist <= 28f &&
                TryUseSkillByName(new[] { "Engage" }, target.Position))
            {
                _engageCd.Restart();
                _pendingSnapBackToWs2 = true;
                await Coroutine.Sleep(250); // respect PoE2 native weapon-swap timing
                return LogicResult.Provided;
            }

            // Freezing Mark stays in WS2 (0.5s CD, triggers Charged Mark + Eternal Mark) — use on Rares/Uniques, Magic, or packs (>= 2).
            if (hpSafeForCast && (isRareOrUnique || target.Rarity == Rarity.Magic || closeHostiles >= 2) && dist <= 48f &&
                (!_freezingMarkCd.IsRunning || _freezingMarkCd.ElapsedMilliseconds >= 4500) &&
                TryUseSkillByName(new[] { "Freezing Mark" }, target.Position))
            {
                _freezingMarkCd.Restart();
                await Coroutine.Sleep(200);
                return LogicResult.Provided;
            }

            // 3. Stage-specific combat rotation
            if (useSquireStage)
            {
                // Frost Bomb FIRST (dynamic CD from skill stats, fallback 6s — applies Elemental Exposure for both Squire and main!).
                int frostBombCdMs = GetSkillStatMs("Frost Bomb", "DisplaySkillCooldownTimeMsIncludingSpeedModifiers", 2500, 6500, 6000);
                if (LokiPoe.Me.HealthPercent >= 75f && dist <= 48f &&
                    (!_frostBombCd.IsRunning || _frostBombCd.ElapsedMilliseconds >= frostBombCdMs) &&
                    TryUseSkillByName(new[] { "Frost Bomb" }, target.Position))
                {
                    _frostBombCd.Restart();
                    await Coroutine.Sleep(150);
                    return LogicResult.Provided;
                }

                // Tornado (dynamic duration from skill stats, fallback 8s — green-gem stat stick, slow + DoT).
                int tornadoCdMs = GetSkillStatMs("Tornado", "SkillEffectDuration", 3500, 9000, 8000);
                if (LokiPoe.Me.HealthPercent >= 75f && dist <= 48f &&
                    (!_tornadoCd.IsRunning || _tornadoCd.ElapsedMilliseconds >= tornadoCdMs) &&
                    TryUseSkillByName(new[] { "Tornado" }, target.Position))
                {
                    _tornadoCd.Restart();
                    await Coroutine.Sleep(120);
                    return LogicResult.Provided;
                }

                // Zero-button Squirechair: walk toward pack so Squire clears, with 10s stall yield to ZoneExplorerTask
                // (never abandon Rarity.Unique bosses after 10s!).
                if (target.Id != _squireLastTargetId)
                {
                    _squireLastTargetId = target.Id;
                    _squireTargetStallSw.Restart();
                }
                else if (target.Rarity != Rarity.Unique &&
                         _squireTargetStallSw.IsRunning &&
                         _squireTargetStallSw.ElapsedMilliseconds >= 10000)
                {
                    if (!_moveLogCd.IsRunning || _moveLogCd.ElapsedMilliseconds >= 5000)
                    {
                        _moveLogCd.Restart();
                        Log.WarnFormat("[SquirechairRoutine] Target '{0}' (dist={1:F1}, meta='{2}') unkilled after 10s — yielding to ZoneExplorerTask.",
                            target.Name, dist, target.Metadata);
                    }
                    return LogicResult.Unprovided;
                }

                // If Engage is ready on a healthy Rare/Unique, close in to <=28f instead of kiting backward out of range.
                if (engageReadyForRare && dist > 28f && dist <= 55f && PlayerMoverManager.Current != null)
                {
                    PlayerMoverManager.Current.MoveTowards(target.Position);
                    await Coroutine.Sleep(80);
                    return LogicResult.Provided;
                }

                // Backline support-kite positioning (38–48f band): stay safely behind main/Squire while keeping ~40 dm aura reach.
                if (!engageReadyForRare && dist < 38f && PlayerMoverManager.Current != null &&
                    (!_kiteCd.IsRunning || _kiteCd.ElapsedMilliseconds >= 600))
                {
                    _kiteCd.Restart();
                    var myPos = LokiPoe.Me.Position;
                    int dx = myPos.X - target.Position.X;
                    int dy = myPos.Y - target.Position.Y;
                    float len = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (len > 0.1f)
                    {
                        var stepBack = new Vector2i(
                            myPos.X + (int)(dx / len * 18f),
                            myPos.Y + (int)(dy / len * 18f));
                        PlayerMoverManager.Current.MoveTowards(stepBack);
                        await Coroutine.Sleep(80);
                        return LogicResult.Provided;
                    }
                }

                if (dist > 48f && PlayerMoverManager.Current != null)
                {
                    PlayerMoverManager.Current.MoveTowards(target.Position);
                    await Coroutine.Sleep(80);
                    return LogicResult.Provided;
                }
                return LogicResult.Provided;
            }

            // Melee leveling stages (1-40 and 41-55):
            // Large Unique bosses (e.g. The Devourer) have unwalkable centers, so engage from 34f (26f for normal/magic).
            float maxMeleeDist = target.Rarity == Rarity.Unique ? 34f : 26f;
            if (dist > maxMeleeDist && PlayerMoverManager.Current != null)
            {
                PlayerMoverManager.Current.MoveTowards(target.Position);
                if (!_moveLogCd.IsRunning || _moveLogCd.ElapsedMilliseconds >= 4000)
                {
                    _moveLogCd.Restart();
                    Log.DebugFormat("[SquirechairRoutine] Closing to '{0}' (dist={1:F1}, max={2:F0}, Lv={3}).", target.Name, dist, maxMeleeDist, level);
                }
                await Coroutine.Sleep(60);
                return LogicResult.Provided;
            }

            if (level >= 41)
            {
                // Ruetoo 41-55 combo (live PoE2 1.0 mechanics):
                // • Engage (424ms Set1 dual Greentusk, 0ms CD, 38 mana): applies Parried (+105% MORE dmg)
                //   + Cold/Potent Exposure + generates Frenzy Charges on hit (without removing Parried!).
                // • Eviscerate (356ms Set1 / 498ms Set2, 0ms CD, 82 mana): RequiresCharges & ConsumesFrenzyChargesOnUse.
                // • Freezing Mark (500ms cast, 500ms CD, 47 mana): buffs extra Cold damage when Marked target freezes.
                int frenzy = 0;
                try { frenzy = LokiPoe.Me.FrenzyCharges; } catch { }

                bool wantEngageFirst = frenzy < 2 && (frenzy == 0 || isRareOrUnique || !_engageCd.IsRunning || _engageCd.ElapsedMilliseconds >= 1800);
                if (wantEngageFirst && TryUseSkillByName(new[] { "Engage" }, target.Position))
                {
                    _engageCd.Restart();
                    await Coroutine.Sleep(250);
                    return LogicResult.Provided;
                }

                if (frenzy > 0 && TryUseSkillByName(new[] { "Eviscerate" }, target.Position))
                {
                    await Coroutine.Sleep(180);
                    return LogicResult.Provided;
                }

                if (TryUseSkillByName(new[] { "Engage" }, target.Position))
                {
                    _engageCd.Restart();
                    await Coroutine.Sleep(180);
                    return LogicResult.Provided;
                }

                if (TryUseFallbackMeleeSkill(target.Position))
                {
                    await Coroutine.Sleep(90);
                    return LogicResult.Provided;
                }
            }
            else
            {
                if (closeHostiles >= 2 &&
                    (TryUseSkillByName(new[] { "Charged Slash" }, target.Position) ||
                     TryUseSkillByName(new[] { "Fangs of Agnar", "ArcticDivide" }, target.Position)))
                {
                    await Coroutine.Sleep(100);
                    return LogicResult.Provided;
                }

                if (TryUseSkillByName(new[] { "Bloodied Blade" }, target.Position) ||
                    TryUseSkillByName(new[] { "Fangs of Agnar", "ArcticDivide" }, target.Position) ||
                    TryUseSkillByName(new[] { "Charged Slash" }, target.Position) ||
                    TryUseSkillByName(new[] { "Engage" }, target.Position) ||
                    TryUseFallbackMeleeSkill(target.Position))
                {
                    await Coroutine.Sleep(90);
                    return LogicResult.Provided;
                }
            }

            return LogicResult.Unprovided;
        }

        private static List<Monster> GetValidHostiles(float maxRange)
        {
            var result = new List<Monster>();
            try
            {
                var mobs = LokiPoe.ObjectManager.GetObjectsByType<Monster>();
                if (mobs == null) return result;
                foreach (var m in mobs)
                {
                    if (m == null || !m.IsValid || !m.IsAliveHostile || !m.IsTargetable || m.IsHidden || m.IsImprisoned || m.CannotDie || m.Distance > maxRange)
                        continue;
                    string meta = m.Metadata ?? string.Empty;
                    string name = m.Name ?? string.Empty;
                    bool ignored = IgnoredDaemonSubstrings.Any(sub =>
                        meta.Contains(sub, StringComparison.OrdinalIgnoreCase) ||
                        name.Contains(sub, StringComparison.OrdinalIgnoreCase));
                    if (!ignored)
                        result.Add(m);
                }
            }
            catch { }
            return result;
        }

        private static bool PlayerHasAura(string namePart)
        {
            try
            {
                var auras = LokiPoe.Me.Auras;
                if (auras == null) return false;
                return auras.Any(a => a != null &&
                    ((a.Name ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase) ||
                     (a.InternalName ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase)));
            }
            catch { return false; }
        }

        private static Monster FindFriendlySquire()
        {
            try
            {
                return LokiPoe.ObjectManager.GetObjectsByType<Monster>()
                    .FirstOrDefault(m => m != null && m.IsValid && !m.IsDead && !m.IsHostile &&
                        ((m.Name ?? string.Empty).Contains("Squire", StringComparison.OrdinalIgnoreCase) ||
                         (m.Metadata ?? string.Empty).Contains("Squire", StringComparison.OrdinalIgnoreCase)));
            }
            catch { return null; }
        }

        private static bool HasFriendlySquire() => FindFriendlySquire() != null;

        private static bool HasSkillAnywhere(string namePart)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.Skills;
                if (skills == null) return false;
                return skills.Any(sk => sk != null &&
                    ((sk.Name ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase) ||
                     (sk.InternalName ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase)));
            }
            catch { return false; }
        }

        private static bool SkillBarHasSkill(string namePart)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.SkillBarSkills;
                if (skills == null) return false;
                return skills.Any(sk => sk != null &&
                    ((sk.Name ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase) ||
                     (sk.InternalName ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase)));
            }
            catch { return false; }
        }

        private static async Task<(bool Confirmed, string Summary, long WaitedMs)> WaitAndVerifyBannerPlacementAsync(int maxWaitMs, int baseDeployed, int baseBanners, int baseRunes)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < maxWaitMs)
            {
                await Coroutine.Sleep(100);
                try
                {
                    var (deployed, bannerObjs, runeObjs) = CountBannerObjects();
                    if (deployed > baseDeployed || bannerObjs > baseBanners || runeObjs > baseRunes)
                        return (true, $"deployed={deployed}(+{deployed - baseDeployed}), banners={bannerObjs}(+{bannerObjs - baseBanners}), runemarks={runeObjs}(+{runeObjs - baseRunes})", sw.ElapsedMilliseconds);
                }
                catch { }
            }
            return (false, $"deployed=0(+0), banners={baseBanners}(+0), runemarks={baseRunes}(+0)", sw.ElapsedMilliseconds);
        }

        private static (int Deployed, int Banners, int Runemarks) CountBannerObjects()
        {
            int deployed = 0, bannerObjs = 0, runeObjs = 0;
            try
            {
                var wb = GetSkillByName("War Banner");
                deployed = wb != null ? wb.NumberDeployed : 0;
                var objs = LokiPoe.ObjectManager.Objects;
                if (objs != null)
                {
                    foreach (var o in objs)
                    {
                        if (o == null || !o.IsValid || o.Distance > 120f) continue;
                        string name = o.Name ?? string.Empty;
                        string meta = o.Metadata ?? string.Empty;
                        if (name.Contains("Banner", StringComparison.OrdinalIgnoreCase) ||
                            meta.Contains("Banner", StringComparison.OrdinalIgnoreCase))
                            bannerObjs++;
                        else if (name.Contains("Runemark", StringComparison.OrdinalIgnoreCase) ||
                                 meta.Contains("Runemark", StringComparison.OrdinalIgnoreCase) ||
                                 meta.Contains("kalguur", StringComparison.OrdinalIgnoreCase))
                            runeObjs++;
                    }
                }
            }
            catch { }
            return (deployed, bannerObjs, runeObjs);
        }

        private static int GetSkillStatMs(string skillNamePart, string statKey, int minMs, int maxMs, int fallbackMs)
        {
            try
            {
                var sk = GetSkillByName(skillNamePart);
                if (sk != null && sk.Stats != null)
                {
                    foreach (var kv in sk.Stats)
                    {
                        if (kv.Key.ToString().Equals(statKey, StringComparison.OrdinalIgnoreCase) && kv.Value > 0)
                            return Math.Clamp(kv.Value, minMs, maxMs);
                    }
                }
            }
            catch { }
            return fallbackMs;
        }

        private static Skill GetSkillByName(string namePart)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.SkillBarSkills;
                if (skills == null) return null;
                return skills.FirstOrDefault(sk => sk != null &&
                    ((sk.Name ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase) ||
                     (sk.InternalName ?? string.Empty).Contains(namePart, StringComparison.OrdinalIgnoreCase)));
            }
            catch { return null; }
        }

        private static int EstimateBannerGloryFillMs(Skill wbSkill)
        {
            try
            {
                if (wbSkill != null && wbSkill.Stats != null)
                {
                    int req = 0, gainPer2sX100 = 0;
                    foreach (var kv in wbSkill.Stats)
                    {
                        string k = kv.Key.ToString();
                        if (k == "VirtualAmountOfGloryRequired" && kv.Value > 0) req = kv.Value;
                        else if (k == "VirtualHundredTimesSkillGloryGainPer2Seconds" && kv.Value > 0) gainPer2sX100 = kv.Value;
                    }
                    if (req > 0 && gainPer2sX100 > 0)
                    {
                        double perSec = (gainPer2sX100 / 100.0) / 2.0;
                        return (int)Math.Clamp((req / perSec) * 1000.0, 12000.0, 90000.0);
                    }
                }
            }
            catch { }
            return 28000;
        }

        private static int GetSkillSlotByName(string[] names)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.SkillBarSkills;
                if (skills == null) return -1;
                foreach (var sk in skills)
                {
                    if (sk == null || sk.IsOnCooldown || !sk.CanUse())
                        continue;
                    string sName = sk.Name ?? string.Empty;
                    string iName = sk.InternalName ?? string.Empty;
                    if (names.Any(n => sName.Contains(n, StringComparison.OrdinalIgnoreCase) ||
                                       iName.Contains(n, StringComparison.OrdinalIgnoreCase)))
                        return sk.Slot;
                }
            }
            catch { }
            return -1;
        }

        private bool TryUseSkillByName(string[] names, Vector2i position)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.SkillBarSkills;
                if (skills == null) return false;
                for (int i = 0; i < skills.Count; i++)
                {
                    var sk = skills[i];
                    if (sk == null || sk.IsOnCooldown || !sk.CanUse())
                        continue;
                    string sName = sk.Name ?? string.Empty;
                    string iName = sk.InternalName ?? string.Empty;
                    if (names.Any(n => sName.Contains(n, StringComparison.OrdinalIgnoreCase) ||
                                       iName.Contains(n, StringComparison.OrdinalIgnoreCase)))
                    {
                        int preSet = 0;
                        try { preSet = LokiPoe.InstanceInfo.WeaponSet; } catch { }
                        var res = LokiPoe.InGameState.SkillBarHud.UseAt(sk.Slot, false, position);
                        if (!_perSkillLogCds.TryGetValue(sName, out var cdSw) || !cdSw.IsRunning || cdSw.ElapsedMilliseconds >= 2000)
                        {
                            int postSet = preSet;
                            try { postSet = LokiPoe.InstanceInfo.WeaponSet; } catch { }
                            if (cdSw == null)
                            {
                                cdSw = Stopwatch.StartNew();
                                _perSkillLogCds[sName] = cdSw;
                            }
                            else cdSw.Restart();
                            Log.InfoFormat("[SquirechairRoutine] Cast '{0}' (slot={1}, result={2}, set={3}->{4}).", sName, sk.Slot, res, preSet, postSet);
                        }
                        return res == LokiPoe.InGameState.UseResult.None;
                    }
                }
            }
            catch { }
            return false;
        }

        private bool TryUseFallbackMeleeSkill(Vector2i position)
        {
            try
            {
                var skills = LokiPoe.InGameState.SkillBarHud.SkillBarSkills;
                if (skills == null) return false;
                foreach (var sk in skills)
                {
                    if (sk == null || sk.IsOnCooldown || !sk.CanUse())
                        continue;
                    string sName = sk.Name ?? string.Empty;
                    string iName = sk.InternalName ?? string.Empty;
                    if (sName.Contains("Move", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Portal", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Dodge", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Walk", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Interact", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Raise Shield", StringComparison.OrdinalIgnoreCase) ||
                        iName.Contains("ShieldBlock", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Parry", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Contagion", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Essence Drain", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Despair", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Unearth", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Spark", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Withering", StringComparison.OrdinalIgnoreCase) ||
                        sName.Contains("Chaos Bolt", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var res = LokiPoe.InGameState.SkillBarHud.UseAt(sk.Slot, false, position);
                    if (!_perSkillLogCds.TryGetValue(sName, out var cdSw) || !cdSw.IsRunning || cdSw.ElapsedMilliseconds >= 2000)
                    {
                        if (cdSw == null)
                        {
                            cdSw = Stopwatch.StartNew();
                            _perSkillLogCds[sName] = cdSw;
                        }
                        else cdSw.Restart();
                        Log.InfoFormat("[SquirechairRoutine] Fallback cast '{0}' (slot={1}, result={2}).", sName, sk.Slot, res);
                    }
                    if (res == LokiPoe.InGameState.UseResult.None)
                        return true;
                }
            }
            catch { }
            return false;
        }
    }
}
