using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DreamPoeBot.BotFramework;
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
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Label = System.Windows.Controls.Label;
using Message = DreamPoeBot.Loki.Bot.Message;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using UserControl = System.Windows.Controls.UserControl;
using Keys = System.Windows.Forms.Keys;
using ConverseResult = DreamPoeBot.Loki.Game.LokiPoe.InGameState.ConverseResult;
using Element = DreamPoeBot.Loki.Element;
using DPB2BotSuite.Routine;

namespace DPB2BotSuite.Bot
{
    public static class BlockedDoorTracker
    {
        private static readonly object SyncRoot = new object();
        private static readonly HashSet<int> BlockedIds = new HashSet<int>();
        private static readonly Dictionary<int, (Stopwatch Sw, long CooldownMs)> CooledDownIds =
            new Dictionary<int, (Stopwatch Sw, long CooldownMs)>();
        private static uint _lastAreaHash;

        public static void SyncAreaHash(uint areaHash)
        {
            lock (SyncRoot)
            {
                if (areaHash != _lastAreaHash)
                {
                    _lastAreaHash = areaHash;
                    BlockedIds.Clear();
                    CooledDownIds.Clear();
                }
            }
        }

        public static void MarkBlocked(int doorId)
        {
            if (doorId <= 0) return;
            lock (SyncRoot)
            {
                CooledDownIds.Remove(doorId);
                BlockedIds.Add(doorId);
            }
        }

        public static void MarkBlockedWithCooldown(int doorId, long cooldownMs)
        {
            if (doorId <= 0 || cooldownMs <= 0) return;
            lock (SyncRoot)
            {
                if (BlockedIds.Contains(doorId))
                    return;
                CooledDownIds[doorId] = (Stopwatch.StartNew(), cooldownMs);
            }
        }

        public static void MarkUnblocked(int doorId)
        {
            if (doorId <= 0) return;
            lock (SyncRoot)
            {
                BlockedIds.Remove(doorId);
                CooledDownIds.Remove(doorId);
            }
        }

        public static bool Contains(int doorId)
        {
            if (doorId <= 0) return false;
            lock (SyncRoot)
            {
                if (BlockedIds.Contains(doorId))
                    return true;
                if (CooledDownIds.TryGetValue(doorId, out var entry))
                {
                    if (entry.Sw != null && entry.Sw.ElapsedMilliseconds < entry.CooldownMs)
                        return true;
                    CooledDownIds.Remove(doorId);
                }
                return false;
            }
        }

        public static void Clear()
        {
            lock (SyncRoot)
            {
                BlockedIds.Clear();
                CooledDownIds.Clear();
            }
        }

        public static bool IsDoorOrGateLike(string name, string metadata)
        {
            string n = name ?? string.Empty;
            string m = metadata ?? string.Empty;
            return n.Contains("Door", StringComparison.OrdinalIgnoreCase) ||
                   m.Contains("Door", StringComparison.OrdinalIgnoreCase) ||
                   n.Contains("Gate", StringComparison.OrdinalIgnoreCase) ||
                   m.Contains("Gate", StringComparison.OrdinalIgnoreCase) ||
                   n.Contains("Memorial Gate", StringComparison.OrdinalIgnoreCase) ||
                   m.Contains("MemorialGate", StringComparison.OrdinalIgnoreCase) ||
                   m.Contains("GraveyardArenaDoor", StringComparison.OrdinalIgnoreCase) ||
                   m.Contains("BeastArenaDoor", StringComparison.OrdinalIgnoreCase) ||
                   n.Contains("Loose Membrane", StringComparison.OrdinalIgnoreCase);
        }
    }

    // =========================================================================
    // TASK 4: CombatTask â€” Delegates to LichChaosRoutine & Arena Ballistas
    // =========================================================================
    public sealed class CombatTask : ITask
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private readonly HashSet<int> _usedArenaMechanismIds = new HashSet<int>();
        private uint _lastAreaHash;
        private readonly Stopwatch _reverseBodyguardLogSw = new Stopwatch();
        private const float ReverseBodyguardHpThreshold = 58f;
        private const float ReverseBodyguardDetectRange = 85f;
        private const float ReverseBodyguardPeelStopDist = 24f;
        private const float ReverseBodyguardSprintDist = 36f;

        private static Player FindDownedPartyAlly(float maxRange = 180f)
        {
            var area = LokiPoe.CurrentWorldArea;
            if (area == null || area.IsTown || area.IsHideoutArea)
                return null;
            var me = LokiPoe.Me;
            if (me == null || !me.IsValid)
                return null;

            int selfId = me.Id;
            string selfName = me.Name?.Trim() ?? string.Empty;
            Player best = null;
            float bestDist = float.MaxValue;

            foreach (var p in LokiPoe.ObjectManager.GetObjectsByType<Player>())
            {
                try
                {
                    if (p == null || !p.IsValid || !p.IsDead || p.Id == selfId)
                        continue;
                    string pName = p.Name?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(selfName) &&
                        string.Equals(pName, selfName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    float dist = p.Distance;
                    if (dist <= maxRange && dist < bestDist)
                    {
                        best = p;
                        bestDist = dist;
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException)
                {
                    continue;
                }
            }
            return best;
        }

        private static Player FindEndangeredPartyAlly()
        {
            var area = LokiPoe.CurrentWorldArea;
            if (area == null || area.IsTown || area.IsHideoutArea)
                return null;
            var me = LokiPoe.Me;
            if (me == null || !me.IsValid)
                return null;

            int selfId = me.Id;
            string selfName = me.Name?.Trim() ?? string.Empty;
            Player best = null;
            float bestHp = float.MaxValue;
            float bestDist = float.MaxValue;

            foreach (var p in LokiPoe.ObjectManager.GetObjectsByType<Player>())
            {
                try
                {
                    if (p == null || !p.IsValid || p.IsDead || p.Id == selfId)
                        continue;
                    string pName = p.Name?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(selfName) &&
                        string.Equals(pName, selfName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    float dist = p.Distance;
                    if (dist > ReverseBodyguardDetectRange)
                        continue;
                    float hp = p.HealthPercent;
                    if (hp >= ReverseBodyguardHpThreshold)
                        continue;
                    if (hp < bestHp || (Math.Abs(hp - bestHp) < 1f && dist < bestDist))
                    {
                        best = p;
                        bestHp = hp;
                        bestDist = dist;
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException)
                {
                    continue;
                }
            }
            return best;
        }

        internal readonly struct ClosedBlockageSnapshot
        {
            public readonly int Id;
            public readonly Vector2i Position;
            public readonly int MinX;
            public readonly int MinY;
            public readonly int MaxX;
            public readonly int MaxY;
            public readonly bool IsUntargetable;

            public ClosedBlockageSnapshot(int id, Vector2i position, int minX, int minY, int maxX, int maxY, bool isUntargetable)
            {
                Id = id;
                Position = position;
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
                IsUntargetable = isUntargetable;
            }
        }

        private static readonly string[] LockedOrBossBlockageTokens =
        {
            "KeyDoor",
            "BossArenaSpikeGate",
            "BossForceFieldDoor",
            "ForceField",
            "MemorialGate",
            "Memorial Gate",
            "GraveyardArenaDoor",
            "GraveyardArenaDoorBlocker",
            "StageBlocking",
            "CryptSecretDoor",
            "LockedDoor",
            "VaultDoor",
            "MachinariumArenaPillar"
        };

        private static bool IsLockedOrBossBlockageMetadata(string metadata, string name)
        {
            string m = metadata ?? string.Empty;
            string n = name ?? string.Empty;
            for (int i = 0; i < LockedOrBossBlockageTokens.Length; i++)
            {
                string tok = LockedOrBossBlockageTokens[i];
                if (m.Contains(tok, StringComparison.OrdinalIgnoreCase) ||
                    n.Contains(tok, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        internal static List<ClosedBlockageSnapshot> CollectClosedBlockages(Vector2i myPos, float maxRadius = 95f)
        {
            var result = new List<ClosedBlockageSnapshot>();
            try
            {
                BlockedDoorTracker.SyncAreaHash(LokiPoe.LocalData.AreaHash);
            }
            catch { }

            foreach (var d in LokiPoe.ObjectManager.GetObjectsByType<TriggerableBlockage>())
            {
                try
                {
                    if (d == null || !d.IsValid || d.IsOpened)
                        continue;

                    string dMeta = d.Metadata ?? string.Empty;
                    if (dMeta.Contains("MegalithBossBlocking", StringComparison.OrdinalIgnoreCase) ||
                        dMeta.Contains("HeightHelper", StringComparison.OrdinalIgnoreCase) ||
                        dMeta.Contains("StoneCircle/Objects/RuneRock", StringComparison.OrdinalIgnoreCase) ||
                        dMeta.Contains("RitualBlocker", StringComparison.OrdinalIgnoreCase))
                        continue;

                    float dist = d.Distance;
                    if (dist > maxRadius)
                        continue;

                    int id = d.Id;
                    bool untargetable = !d.IsTargetable;
                    if (!untargetable && !BlockedDoorTracker.Contains(id) && !IsLockedOrBossBlockageMetadata(d.Metadata, d.Name))
                        continue;

                    Vector2i pos = d.Position;
                    Vector2i bMin = d.BoundsMin;
                    Vector2i bMax = d.BoundsMax;
                    int minX, minY, maxX, maxY;
                    if (bMin != Vector2i.Zero && bMax != Vector2i.Zero && bMax.X >= bMin.X && bMax.Y >= bMin.Y)
                    {
                        minX = bMin.X - 4;
                        minY = bMin.Y - 4;
                        maxX = bMax.X + 4;
                        maxY = bMax.Y + 4;
                    }
                    else
                    {
                        minX = pos.X - 12;
                        minY = pos.Y - 12;
                        maxX = pos.X + 12;
                        maxY = pos.Y + 12;
                    }

                    result.Add(new ClosedBlockageSnapshot(id, pos, minX, minY, maxX, maxY, untargetable));
                }
                catch (InvalidDataException)
                {
                    continue;
                }
            }

            return result;
        }

        private static bool ClipLiangBarskySlab(double p, double q, ref double t0, ref double t1)
        {
            if (Math.Abs(p) < 1e-9)
                return q >= 0.0;

            double r = q / p;
            if (p < 0.0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }

        internal static bool IsBlockedByClosedBlockage(Vector2i myPos, Vector2i targetPos, IReadOnlyList<ClosedBlockageSnapshot> blockages)
        {
            if (blockages == null || blockages.Count == 0)
                return false;

            double dx = targetPos.X - myPos.X;
            double dy = targetPos.Y - myPos.Y;

            for (int i = 0; i < blockages.Count; i++)
            {
                var b = blockages[i];

                // Inside-AABB fallback: use half-plane dot check relative to blockage center
                if (myPos.X >= b.MinX && myPos.X <= b.MaxX && myPos.Y >= b.MinY && myPos.Y <= b.MaxY)
                {
                    long dot = (long)(targetPos.X - b.Position.X) * (myPos.X - b.Position.X) +
                               (long)(targetPos.Y - b.Position.Y) * (myPos.Y - b.Position.Y);
                    if (dot < 0 && myPos.Distance(targetPos) > myPos.Distance(b.Position))
                        return true;
                    continue;
                }

                double t0 = 0.0;
                double t1 = 1.0;
                if (ClipLiangBarskySlab(-dx, myPos.X - b.MinX, ref t0, ref t1) &&
                    ClipLiangBarskySlab(dx, b.MaxX - myPos.X, ref t0, ref t1) &&
                    ClipLiangBarskySlab(-dy, myPos.Y - b.MinY, ref t0, ref t1) &&
                    ClipLiangBarskySlab(dy, b.MaxY - myPos.Y, ref t0, ref t1) &&
                    t0 <= t1)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool ShouldInterruptCombatForReverseBodyguard(float allyDist, float nearestHostileDist)
        {
            return allyDist > 65f || nearestHostileDist > 45f;
        }

        public string Name => "CombatTask";
        public string Description => "Invokes RoutineManager.Current.Logic('hook_combat') and fires Boss Arena Ballistas when required.";
        public string Author => "Antigravity";
        public string Version => "1.1.0";

        public static bool IsCampaignSpeedrunRushForMode(bool rushObjectives, BotOperatingMode operatingMode)
        {
            return rushObjectives && operatingMode != BotOperatingMode.PartyFollowLeader;
        }

        internal static bool IsCampaignSpeedrunRush()
        {
            var area = LokiPoe.CurrentWorldArea;
            return IsCampaignSpeedrunRushForMode(
                       DPB2CoreSettings.Instance.RushObjectives,
                       DPB2CoreSettings.Instance.BotOperatingMode) &&
                   area != null &&
                   !area.IsMap &&
                   !AtlasProgressionService.IsEndgameLeagueSubArea(area) &&
                   !area.IsTown &&
                   !area.IsHideoutArea &&
                   !FarmFallbackCoordinator.IsFarmModeActive &&
                   !LootAndInteractTask.IsUltimatumArea();
        }

        internal static bool IsFreythornQuestZone()
        {
            var area = LokiPoe.CurrentWorldArea;
            if (area == null) return false;
            return string.Equals(area.Id, "G1_12", StringComparison.OrdinalIgnoreCase) ||
                   (area.Name ?? string.Empty).Contains("Freythorn", StringComparison.OrdinalIgnoreCase);
        }

        private readonly Stopwatch _ballistaClockSw = Stopwatch.StartNew();
        private readonly Dictionary<int, long> _ballistaCooldownUntilMs = new Dictionary<int, long>();
        private float _lastPrisonerHp = 100f;
        private long _prisonerRegenWindowUntilMs;
        private long _lastYieldQuestLogMs = -5000L;

        public void Start()
        {
            _usedArenaMechanismIds.Clear();
            _ballistaCooldownUntilMs.Clear();
            _lastPrisonerHp = 100f;
            _prisonerRegenWindowUntilMs = 0;
            _lastPrisonerHp = 100f;
            _prisonerRegenWindowUntilMs = 0;
        }
        public void Tick()
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null) return;
            uint hash = LokiPoe.LocalData.AreaHash;
            if (hash != _lastAreaHash)
            {
                _lastAreaHash = hash;
                _usedArenaMechanismIds.Clear();
                _ballistaCooldownUntilMs.Clear();
                _lastPrisonerHp = 100f;
                _prisonerRegenWindowUntilMs = 0;
                _lastPrisonerHp = 100f;
                _prisonerRegenWindowUntilMs = 0;
            }
        }
        public void Stop() { }
        public MessageResult Message(Message message) => MessageResult.Unprocessed;
        public async Task<LogicResult> Logic(Logic logic) => LogicResult.Unprovided;

        public async Task<bool> Run()
        {
            if (!BotManager.IsRunning || !LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            try
            {
                bool handled = await RunInternalAsync();
                if (handled)
                    ZoneExplorerTask.NotifyExternalTaskActive();
                return handled;
            }
            catch (Exception ex) when (!BotManager.IsRunning || !LokiPoe.IsInGame || !LokiPoe.ProcessHookManager.IsEnabled ||
                                       (ex.Message != null && ex.Message.Contains("SoftMagic", StringComparison.OrdinalIgnoreCase)))
            {
                Log.DebugFormat("[CombatTask] Suppressing shutdown/auth exception: {0}", ex.Message);
                return false;
            }
        }

        private async Task<bool> RunInternalAsync()
        {
            var combatProfSw = Stopwatch.StartNew();
            if (!BotManager.IsRunning || !LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            // Yield to NpcDialogTask if RewardUi is open, or if NpcDialogUi is open on a non-vendor quest dialog
            if (LokiPoe.InGameState.RewardUi.IsOpened)
                return false;
            if (LokiPoe.InGameState.NpcDialogUi.IsOpened &&
                (LokiPoe.InGameState.NpcDialogUi.DialogDepth != 1 ||
                 !(LokiPoe.InGameState.NpcDialogUi.Title ?? string.Empty).Contains("Renly", StringComparison.OrdinalIgnoreCase)))
                return false;

            uint currentHash = LokiPoe.LocalData.AreaHash;

            if (LokiPoe.CurrentWorldArea == null || LokiPoe.CurrentWorldArea.IsTown || LokiPoe.CurrentWorldArea.IsHideoutArea)
                return false;

            if (!DPB2CoreSettings.Instance.EnableCombat)
                return false;

            // Respect Grace Period invulnerability on zone entry unless hostiles are in immediate melee range
            if (LokiPoe.Me.HasAura("Grace Period"))
            {
                bool nearThreat = false;
                foreach (var m in LokiPoe.ObjectManager.GetObjectsByType<Monster>())
                {
                    try
                    {
                        if (m != null && m.IsValid && m.IsAliveHostile && m.Distance <= 20f && !LichChaosRoutine.IsIgnoredDaemonEntity(m))
                        {
                            nearThreat = true;
                            break;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException) { continue; }
                }
                if (!nearThreat)
                    return false;
            }

            // Mid-Combat Boss Arena Mechanism Check (The Prisoner in Solitary Confinement G4_ AND Endgame Map variant
            // "The Shackled Horror" / PrisonerBossMAP_ in MapStronghold etc.):
            // At ~50%, ~25%, and ~10% HP (or whenever actively regenerating up to ~85%), impale with a targetable Ballista!
            string prisonerName = null;
            float prisonerHp = 0f;
            long nowBallistaMs = _ballistaClockSw.ElapsedMilliseconds;
            string combatAreaId = LokiPoe.CurrentWorldArea?.Id ?? string.Empty;
            if (combatAreaId.StartsWith("G4_", StringComparison.OrdinalIgnoreCase) || LokiPoe.CurrentWorldArea?.IsMap == true)
            {
                foreach (var m in LokiPoe.ObjectManager.GetObjectsByType<Monster>())
                {
                    try
                    {
                        if (m != null && m.IsValid && m.IsAliveHostile && m.Rarity == Rarity.Unique &&
                            ((m.Name != null && m.Name.Contains("Prisoner", StringComparison.OrdinalIgnoreCase)) ||
                             (m.Metadata != null && m.Metadata.Contains("PrisonerBoss", StringComparison.OrdinalIgnoreCase))))
                        {
                            prisonerName = m.Name;
                            prisonerHp = m.HealthPercent;
                            if (_lastPrisonerHp > 0f && prisonerHp > _lastPrisonerHp + 0.05f)
                                _prisonerRegenWindowUntilMs = nowBallistaMs + 6000L;
                            else if (prisonerHp < _lastPrisonerHp - 1.0f)
                                _prisonerRegenWindowUntilMs = 0;
                            _lastPrisonerHp = prisonerHp;
                            break;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException) { continue; }
                }
            }

            bool useBallistaPromptActive = prisonerName != null &&
                Poe2CampaignSpeedrunRouter.GetActiveQuestTrackerTexts().Any(q =>
                    q.Contains("Ballista", StringComparison.OrdinalIgnoreCase));

            bool prisonerAtBallistaPhase = prisonerName != null && prisonerHp <= 55f;
            bool prisonerRegenerating = prisonerName != null && prisonerHp <= 85f && nowBallistaMs < _prisonerRegenWindowUntilMs;
            bool prisonerNeedsBallista = useBallistaPromptActive || prisonerAtBallistaPhase || prisonerRegenerating;
            string ballistaReason = useBallistaPromptActive ? "prompt" : (prisonerRegenerating ? "regen" : "phase<=55%");

            if (prisonerNeedsBallista)
            {
                NetworkObject ballista = null;
                int ballistaId = 0;
                string ballistaName = string.Empty;
                float ballistaDist = float.MaxValue;
                Vector2i ballistaPos = Vector2i.Zero;

                foreach (var o in LokiPoe.ObjectManager.Objects)
                {
                    try
                    {
                        if (o == null || !o.IsValid || !o.IsTargetable)
                            continue;
                        int oid = o.Id;
                        if (_ballistaCooldownUntilMs.TryGetValue(oid, out long cdUntil) && nowBallistaMs < cdUntil)
                            continue;
                        float oDist = o.Distance;
                        if (oDist > 220f)
                            continue;
                        string oName = o.Name ?? string.Empty;
                        string oMeta = o.Metadata ?? string.Empty;
                        if (!oName.Contains("Ballista", StringComparison.OrdinalIgnoreCase) &&
                            !oMeta.Contains("Ballista", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (oDist < ballistaDist)
                        {
                            ballista = o;
                            ballistaId = oid;
                            ballistaName = oName;
                            ballistaDist = oDist;
                            ballistaPos = o.Position;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException) { continue; }
                }

                if (ballista != null)
                {
                    if (ballistaDist > 16f)
                    {
                        Vector2i walkPos = ExilePather.IsWalkable(ballistaPos)
                            ? ballistaPos
                            : ExilePather.FastWalkablePositionFor(ballistaPos, 25, true);
                        if (walkPos == Vector2i.Zero) walkPos = ballistaPos;
                        PlayerMoverManager.Current?.MoveTowards(walkPos);
                        await Coroutine.Sleep(45);
                        return true;
                    }

                    _ballistaCooldownUntilMs[ballistaId] = nowBallistaMs + (useBallistaPromptActive ? 2500L : 5000L);
                    _prisonerRegenWindowUntilMs = 0;
                    Log.InfoFormat("[CombatTask] Firing Arena Ballista '{0}' (Id={1}, reason={2}, Dist={3:F0}) against '{4}' at {5:F1}% HP!",
                        ballistaName, ballistaId, ballistaReason, ballistaDist, prisonerName, prisonerHp);
                    await Coroutines.InteractWith(ballista, false);
                    await Coroutine.Sleep(200);
                    return true;
                }
            }

            Vector2i myPos = LokiPoe.MyPosition;
            var closedBlockages95 = CollectClosedBlockages(myPos, 95f);

            // Quest Interactable Yield: do not let CombatTask starve reachable unactivated quest mechanisms/NPCs <= 45f
            if (!LootAndInteractTask.IsUltimatumArea())
            {
                bool hasImmediateHostile20 = false;
                foreach (var m in LokiPoe.ObjectManager.GetObjectsByType<Monster>())
                {
                    try
                    {
                        if (m == null || !m.IsValid || !m.IsAliveHostile || !m.IsTargetable)
                            continue;
                        if (m.CannotDie || m.IsHidden || m.IsImprisoned)
                            continue;
                        if (m.Distance > 20f)
                            continue;
                        if (LichChaosRoutine.IsIgnoredDaemonEntity(m) || LichChaosRoutine.IsDamageImmune(m))
                            continue;
                        Vector2i mPos = m.Position;
                        if (IsBlockedByClosedBlockage(myPos, mPos, closedBlockages95))
                            continue;
                        hasImmediateHostile20 = true;
                        break;
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is NullReferenceException) { continue; }
                }

                bool isHybridOrCi = LokiPoe.Me.EnergyShieldMax >= LokiPoe.Me.MaxHealth * 0.4f;
                bool lowHpInDanger = LokiPoe.Me.HealthPercent <= 60f || (isHybridOrCi && LokiPoe.Me.EnergyShieldPercent <= 30f);

                if (LokiPoe.InGameState.NPCBuyWindowUi.IsOpened && !lowHpInDanger && !hasImmediateHostile20)
                {
                    return false;
                }

                if (prisonerName == null && !lowHpInDanger && !hasImmediateHostile20 &&
                    LootAndInteractTask.TryFindPriorityQuestInteractable(myPos, 45f, closedBlockages95, out var questObj))
                {
                    string qName = string.Empty;
                    float qDist = 0f;
                    try
                    {
                        qName = questObj.Name ?? string.Empty;
                        qDist = questObj.Distance;
                    }
                    catch (InvalidDataException) { }
                    if (_ballistaClockSw.ElapsedMilliseconds >= _lastYieldQuestLogMs + 3000L)
                    {
                        _lastYieldQuestLogMs = _ballistaClockSw.ElapsedMilliseconds;
                        Log.DebugFormat("[CombatTask] Yielding combat to LootAndInteractTask for nearby quest interactable '{0}' (dist={1:F1}f).",
                            qName, qDist);
                    }
                    return false;
                }
            }

            var routine = RoutineManager.Current;
            if (routine == null)
                return false;

            bool inFarmZone = FarmFallbackCoordinator.IsFarmModeActive &&
                string.Equals(LokiPoe.CurrentWorldArea.Id, FarmFallbackCoordinator.FarmTargetAreaId, StringComparison.OrdinalIgnoreCase);
            bool speedrunRush = !inFarmZone && IsCampaignSpeedrunRush();
            bool onXpPace = true;
            if (speedrunRush)
            {
                onXpPace = LichChaosRoutine.IsOnOrAboveSafeXpCurve(out _, out _, out _);
            }

            // Preserve L7737-7752 closedUntargetableDoors KeyDoor query (hardened against InvalidDataException)
            var closedUntargetableDoors = new List<Vector2i>();
            foreach (var d in LokiPoe.ObjectManager.GetObjectsByType<TriggerableBlockage>())
            {
                try
                {
                    if (d != null && d.IsValid && !d.IsOpened && !d.IsTargetable && d.Distance <= 65f)
                    {
                        string dm = d.Metadata ?? string.Empty;
                        if (!dm.Contains("HeightHelper", StringComparison.OrdinalIgnoreCase) &&
                            !dm.Contains("MegalithBossBlocking", StringComparison.OrdinalIgnoreCase) &&
                            !dm.Contains("StoneCircle/Objects/RuneRock", StringComparison.OrdinalIgnoreCase) &&
                            !dm.Contains("RitualBlocker", StringComparison.OrdinalIgnoreCase))
                            closedUntargetableDoors.Add(d.Position);
                    }
                }
                catch (InvalidDataException) { continue; }
            }

            float maxMonsterDist = inFarmZone ? 125f : ((string.Equals(LokiPoe.CurrentWorldArea?.Id, "G4_10", StringComparison.OrdinalIgnoreCase) || string.Equals(LokiPoe.CurrentWorldArea?.Id, "G5_6", StringComparison.OrdinalIgnoreCase)) ? 250f : 100f);
            var liveMonsters = new List<(Monster Monster, Vector2i Position, Rarity Rarity, float Distance)>();
            foreach (var m in LokiPoe.ObjectManager.GetObjectsByType<Monster>())
            {
                try
                {
                    if (m == null || !m.IsValid || !m.IsAliveHostile || !m.IsTargetable)
                        continue;
                    if (m.CannotDie || m.IsHidden || m.IsImprisoned)
                        continue;
                    float mDist = m.Distance;
                    if (mDist > maxMonsterDist)
                        continue;
                    if (LichChaosRoutine.IsIgnoredDaemonEntity(m) || LichChaosRoutine.IsDamageImmune(m))
                        continue;
                    if (FarmFallbackCoordinator.IsFarmModeActive &&
                        string.Equals(LokiPoe.CurrentWorldArea?.Id, "G4_10", StringComparison.OrdinalIgnoreCase) &&
                        m.Rarity == Rarity.Unique &&
                        ((m.Name ?? string.Empty).Contains("Benedictus", StringComparison.OrdinalIgnoreCase) ||
                         (m.Metadata ?? string.Empty).Contains("TwilightOrderOverlord", StringComparison.OrdinalIgnoreCase)))
                        continue;

                    Vector2i mPos = m.Position;
                    Rarity mRarity = m.Rarity;

                    // Preserved KeyDoor dot-product exclusion for non-Unique monsters
                    bool blockedByUntargetableDoor = false;
                    if (mRarity != Rarity.Unique)
                    {
                        float myToM = myPos.Distance(mPos);
                        for (int i = 0; i < closedUntargetableDoors.Count; i++)
                        {
                            var dPos = closedUntargetableDoors[i];
                            long dot = (long)(mPos.X - dPos.X) * (myPos.X - dPos.X) +
                                       (long)(mPos.Y - dPos.Y) * (myPos.Y - dPos.Y);
                            if (dot < 0 && myToM > myPos.Distance(dPos))
                            {
                                blockedByUntargetableDoor = true;
                                break;
                            }
                        }
                    }
                    if (blockedByUntargetableDoor)
                        continue;

                    // Generalized 95f segment-AABB blockage exclusion (covers ALL rarities including Unique!)
                    if (IsBlockedByClosedBlockage(myPos, mPos, closedBlockages95))
                        continue;

                    if (mRarity == Rarity.Unique)
                    {
                        try
                        {
                            uint curHash = LokiPoe.LocalData.AreaHash;
                            if (curHash != 0 && !DPB2BotSuite.Routine.LichChaosRoutine.IsIgnoredDaemonEntity(m))
                                EndgameMapTask.RecordBossSeenLive(curHash, mPos, EndgameMapTask.IsActualMapBoss(m), m.Health > 0);
                        }
                        catch { }
                    }

                    liveMonsters.Add((m, mPos, mRarity, mDist));
                }
                catch (InvalidDataException) { continue; }
            }

            // Decision 2: Pure Speedrun + Auto XP-Floor Catch-Up
            // Skip scattered non-blocking packs when on XP pace; widen to <=70f Magic/Rare packs when below SafeMargin.
            bool closedBossSpikeGate = false;
            if (speedrunRush)
            {
                try
                {
                    closedBossSpikeGate = LokiPoe.ObjectManager.GetObjectsByType<TriggerableBlockage>()
                        .Any(b => b != null && b.IsValid && !b.IsOpened && b.Distance <= 90f &&
                                  b.Metadata != null &&
                                  (b.Metadata.Contains("BossArenaSpikeGate", StringComparison.OrdinalIgnoreCase) ||
                                   b.Metadata.Contains("BossForceFieldDoor", StringComparison.OrdinalIgnoreCase)));
                }
                catch { }
            }

            bool isPartyBodyguard = DPB2CoreSettings.Instance.BotOperatingMode == BotOperatingMode.PartyFollowLeader;
            bool inEndgameMap = LokiPoe.CurrentWorldArea?.IsMap == true;
            Player endangeredAlly = !isPartyBodyguard ? FindEndangeredPartyAlly() : null;
            Player downedAlly = !isPartyBodyguard ? FindDownedPartyAlly(180f) : null;
            float nearestHostileDist = liveMonsters.Count > 0
                ? liveMonsters.Min(m => m.Monster != null && m.Monster.IsValid ? m.Distance : float.MaxValue)
                : float.MaxValue;
            if (endangeredAlly != null)
            {
                Vector2i allyPos = endangeredAlly.Position;
                float allyDist = endangeredAlly.Distance;
                float allyHp = endangeredAlly.HealthPercent;
                string allyName = endangeredAlly.Name ?? "Ally";
                if (!_reverseBodyguardLogSw.IsRunning || _reverseBodyguardLogSw.ElapsedMilliseconds >= 2000L)
                {
                    _reverseBodyguardLogSw.Restart();
                    Log.InfoFormat("[ReverseBodyguard] Peeling back to protect '{0}' (HP={1:F0}%, dist={2:F1}, monsters={3}, nearestHostile={4:F1}).",
                        allyName, allyHp, allyDist, liveMonsters.Count, nearestHostileDist);
                }

                // Sprint back into aura/peel range only when truly separated (>65f) or no hostiles are within 45f;
                // when hostiles are already right on us (<=45f) and ally is within 65f, stay and kill the pack instead of interrupting casts.
                if (allyDist > ReverseBodyguardSprintDist &&
                    ShouldInterruptCombatForReverseBodyguard(allyDist, nearestHostileDist) &&
                    PlayerMoverManager.Current != null)
                {
                    Vector2i walkableAlly = ExilePather.IsWalkable(allyPos)
                        ? allyPos
                        : ExilePather.FastWalkablePositionFor(allyPos, 24, true);
                    if (walkableAlly != Vector2i.Zero &&
                        ExilePather.PathExistsBetween(myPos, walkableAlly) &&
                        PlayerMoverManager.Current.MoveTowards(walkableAlly))
                    {
                        await Coroutine.Sleep(45);
                        return true;
                    }
                }
            }

            if (speedrunRush && prisonerName == null && endangeredAlly == null)
            {
                bool freythornRitualActive = false;
                if (IsFreythornQuestZone())
                {
                    try { freythornRitualActive = LokiPoe.InstanceInfo.Ritual.IsRitualActive; } catch { }
                }
                bool isHybridOrCiCheck = LokiPoe.Me.EnergyShieldMax >= LokiPoe.Me.MaxHealth * 0.4f;
                bool lowHpEngage = LokiPoe.Me.HealthPercent <= 65f || (isHybridOrCiCheck && LokiPoe.Me.EnergyShieldPercent <= 30f);

                if (!freythornRitualActive && !lowHpEngage)
                {
                    int within38Count = 0;
                    bool shouldEngageSpeedrun = false;
                    float rareCeiling = onXpPace ? 50f : 70f;
                    for (int i = 0; i < liveMonsters.Count; i++)
                    {
                        var em = liveMonsters[i];
                        if (em.Distance <= 38f)
                            within38Count++;
                        if (em.Distance <= 36f ||
                            (closedBossSpikeGate && em.Rarity == Rarity.Unique && em.Distance <= 250f) ||
                            (em.Rarity >= Rarity.Rare && em.Distance <= rareCeiling) ||
                            (!onXpPace && em.Rarity >= Rarity.Magic && em.Distance <= 70f))
                        {
                            shouldEngageSpeedrun = true;
                            break;
                        }
                    }
                    if (!shouldEngageSpeedrun && within38Count >= 3)
                        shouldEngageSpeedrun = true;

                    if (!shouldEngageSpeedrun)
                    {
                        if (liveMonsters.Count == 0)
                        {
                            var postRes = await routine.Logic(new Logic("hook_combat", this));
                            if (postRes == LogicResult.Provided)
                                return true;
                        }
                        return false;
                    }
                }
            }

            // Azmeri Wisp Tether Leash & Trail Empowerment:
            // 1) Never skip Normal stragglers within <= 40f of an active roaming Wisp (killing SpiritTouched packs scales final empowerment!)
            // 2) If pulled > 52f from the Wisp, leash back toward wispPos unless pinned by melee (<= 14f) or fighting a Possessed Rare/Unique!
            bool wispTetherActive = ZoneExplorerTask.TryGetActiveAzmeriWispTether(out Vector2i wispPos, out _, out _);
            if (wispTetherActive && myPos.Distance(wispPos) > 52f && PlayerMoverManager.Current != null)
            {
                bool pinnedMelee14 = liveMonsters.Any(m => m.Distance <= 14f);
                bool fightingPossessedHost = liveMonsters.Any(m => m.Rarity >= Rarity.Rare && LichChaosRoutine.IsMonsterSpiritPossessed(m.Monster));
                if (!pinnedMelee14 && !fightingPossessedHost && PlayerMoverManager.Current.MoveTowards(wispPos))
                {
                    await Coroutine.Sleep(45);
                    return true;
                }
            }

            bool inCampaignTransit = !isPartyBodyguard &&
                !inEndgameMap &&
                !inFarmZone &&
                !AtlasProgressionService.IsEndgameLeagueSubArea(LokiPoe.CurrentWorldArea) &&
                !closedBossSpikeGate &&
                prisonerName == null;
            Vector2i fwdSegStart = Vector2i.Zero;
            Vector2i fwdSegEnd = Vector2i.Zero;
            bool hasForwardSeg = inCampaignTransit && ZoneExplorerTask.TryGetActiveForwardSegment(out fwdSegStart, out fwdSegEnd);
            if (hasForwardSeg && liveMonsters.Count > 0)
            {
                bool isHybridOrCiCorridor = LokiPoe.Me.EnergyShieldMax >= LokiPoe.Me.MaxHealth * 0.4f;
                bool lowHpCorridor = LokiPoe.Me.HealthPercent <= 65f || (isHybridOrCiCorridor && LokiPoe.Me.EnergyShieldPercent <= 30f);
                if (!lowHpCorridor && !IsFreythornQuestZone())
                {
                    int preCorridorCount = liveMonsters.Count;
                    liveMonsters = liveMonsters
                        .Where(m => IsInCampaignCorridor(myPos, m.Position, fwdSegStart, fwdSegEnd, true, m.Rarity))
                        .ToList();
                    if (preCorridorCount > 0 && liveMonsters.Count == 0)
                        return false;
                }
            }

            // Endgame Map Straggler Skip: skip isolated 1-3 Rarity.Normal stragglers (> 20f) so mapping stays fast and fluid,
            // EXCEPT inside an active Ritual arena, active Abyss, near a live RitualBlocker, or closed Boss gate where every mob must die.
            bool inActiveAbyss = LootAndInteractTask.HasActiveAbyssEncounter(LokiPoe.LocalData.AreaHash, myPos, out _);
            bool hasNearbyRitualBlocker = LokiPoe.ObjectManager.Objects.Any(o =>
                o != null && o.IsValid && o.Distance <= 50f &&
                (o.Metadata ?? string.Empty).Contains("RitualBlocker", StringComparison.OrdinalIgnoreCase));
            if (inEndgameMap &&
                endangeredAlly == null &&
                downedAlly == null &&
                !ZoneExplorerTask.IsActiveRitualArena(myPos) &&
                !inActiveAbyss &&
                !hasNearbyRitualBlocker &&
                !closedBossSpikeGate &&
                liveMonsters.Count > 0 &&
                liveMonsters.Count <= 4 &&
                liveMonsters.All(m => m.Rarity == Rarity.Normal && m.Distance > 16f &&
                                      (!wispTetherActive || m.Position.Distance(wispPos) > 40f) &&
                                      !LichChaosRoutine.IsMonsterSpiritTouched(m.Monster)))
            {
                bool isHybridOrCiStraggler = LokiPoe.Me.EnergyShieldMax >= LokiPoe.Me.MaxHealth * 0.4f;
                bool lowHpStraggler = LokiPoe.Me.HealthPercent <= 60f || (isHybridOrCiStraggler && LokiPoe.Me.EnergyShieldPercent <= 30f);
                if (!lowHpStraggler)
                    return false;
            }

            // Sprint-click nearby Clasped Hand / BreachHand / BreachChest (<=65f) during non-lethal Breach combat
            if (inEndgameMap &&
                !isPartyBodyguard &&
                endangeredAlly == null &&
                downedAlly == null &&
                !ZoneExplorerTask.IsActiveRitualArena(myPos) &&
                !inActiveAbyss &&
                LootAndInteractTask.HasNearbyActionableBreachHand(65f))
            {
                return false;
            }

            long preRoutineMs = combatProfSw.ElapsedMilliseconds;
            var res = await routine.Logic(new Logic("hook_combat", this));
            long routineMs = combatProfSw.ElapsedMilliseconds - preRoutineMs;
            if (combatProfSw.ElapsedMilliseconds >= 500)
            {
                Log.WarnFormat("[CombatTask] Slow combat breakdown: total={0}ms (pre={1}ms, routine={2}ms, res={3}, monsters={4}).",
                    combatProfSw.ElapsedMilliseconds, preRoutineMs, routineMs, res, liveMonsters.Count);
            }
            if (res == LogicResult.Provided)
                return true;

            // Dot-and-Dash Rush: when <= 5 Normal/Magic mobs remain (> 14f away, no Rare/Unique, outside Ritual/Abyss/RitualBlocker/boss gate),
            // do not walk back to pull them after LichChaosRoutine yielded Unprovided.
            if (inEndgameMap &&
                endangeredAlly == null &&
                downedAlly == null &&
                !ZoneExplorerTask.IsActiveRitualArena(myPos) &&
                !inActiveAbyss &&
                !hasNearbyRitualBlocker &&
                !closedBossSpikeGate &&
                LichChaosRoutineSettings.Instance.EnableDotAndDashMapClear &&
                liveMonsters.Count > 0 &&
                liveMonsters.Count <= 8 &&
                liveMonsters.All(m => m.Rarity < Rarity.Magic && m.Distance > 16f))
            {
                bool rushLowHpOrEs = LokiPoe.Me.HealthPercent <= 60f ||
                                     (LokiPoe.Me.EnergyShieldMax > 0 && LokiPoe.Me.EnergyShieldPercent <= 35f);
                if (!rushLowHpOrEs)
                    return false;
            }

            if (liveMonsters.Count > 0 && PlayerMoverManager.Current != null)
            {
                var eligiblePullPool = (wispTetherActive
                    ? liveMonsters.Where(m => m.Position.Distance(wispPos) <= 48f ||
                                              (m.Rarity >= Rarity.Rare && LichChaosRoutine.IsMonsterSpiritPossessed(m.Monster)))
                    : liveMonsters)
                    .Where(m => m.Monster != null && !LichChaosRoutine.IsTargetBlacklisted(m.Monster.Id))
                    .Where(m => !(m.Rarity != Rarity.Unique && m.Distance <= 20f &&
                                  !ExilePather.CanObjectSee(myPos, m.Position, out _) &&
                                  (!ExilePather.IsWalkable(m.Position) ||
                                   (m.Monster.Metadata ?? string.Empty).Contains("BloodDrone", StringComparison.OrdinalIgnoreCase))))
                    .ToList();
                if (eligiblePullPool.Count == 0)
                    return false;

                Vector2i pullTargetPos = Vector2i.Zero;
                bool foundPullTarget = false;
                bool isDeliriumFogSprint = AtlasProgressionService.IsTimedDeliriumMirrorSprintActive();

                if (!isDeliriumFogSprint && (inFarmZone || eligiblePullPool.Any(m => m.Rarity == Rarity.Unique)))
                {
                    float bestDist = float.MaxValue;
                    for (int i = 0; i < eligiblePullPool.Count; i++)
                    {
                        var entry = eligiblePullPool[i];
                        if (entry.Distance < bestDist && ExilePather.PathExistsBetween(myPos, entry.Position))
                        {
                            bestDist = entry.Distance;
                            pullTargetPos = entry.Position;
                            foundPullTarget = true;
                        }
                    }
                }
                else if (speedrunRush)
                {
                    int totalWithin38 = 0;
                    for (int i = 0; i < eligiblePullPool.Count; i++)
                    {
                        if (eligiblePullPool[i].Distance <= 38f)
                            totalWithin38++;
                    }

                    int bestTier = -1;
                    float bestDist = float.MaxValue;
                    float rarePullMax = onXpPace ? 50f : 70f;
                    for (int i = 0; i < eligiblePullPool.Count; i++)
                    {
                        var entry = eligiblePullPool[i];
                        bool eligible =
                            (closedBossSpikeGate && entry.Rarity == Rarity.Unique && entry.Distance <= 90f) ||
                            (entry.Rarity >= Rarity.Rare && entry.Distance <= rarePullMax) ||
                            (!onXpPace && entry.Rarity >= Rarity.Magic && entry.Distance <= 70f) ||
                            entry.Distance <= 24f ||
                            (totalWithin38 >= 5 && entry.Distance <= 38f);
                        if (!eligible)
                            continue;

                        int tier = entry.Rarity >= Rarity.Rare ? 2 : (entry.Rarity == Rarity.Magic ? 1 : 0);
                        if (tier < bestTier || (tier == bestTier && entry.Distance >= bestDist))
                            continue;

                        if (!ExilePather.PathExistsBetween(myPos, entry.Position))
                            continue;

                        bestTier = tier;
                        bestDist = entry.Distance;
                        pullTargetPos = entry.Position;
                        foundPullTarget = true;
                    }
                }
                else
                {
                    bool rush = DPB2CoreSettings.Instance.RushObjectives && !isPartyBodyguard;
                    Player partyLeaderObj = null;
                    if (isPartyBodyguard)
                    {
                        string leaderName = DPB2CoreSettings.Instance.PartyLeaderCharacterName?.Trim() ?? string.Empty;
                        if (!string.IsNullOrEmpty(leaderName))
                        {
                            try
                            {
                                partyLeaderObj = LokiPoe.ObjectManager.GetObjectsByType<Player>()
                                    .FirstOrDefault(p => p != null && p.IsValid &&
                                                         string.Equals(p.Name?.Trim(), leaderName, StringComparison.OrdinalIgnoreCase));
                            }
                            catch { }
                        }
                    }
                    int bestTier = -1;
                    float bestDist = float.MaxValue;
                    for (int i = 0; i < eligiblePullPool.Count; i++)
                    {
                        var entry = eligiblePullPool[i];
                        bool nearActiveWisp = wispTetherActive && entry.Position.Distance(wispPos) <= 40f;
                        bool isRogueExile = entry.Monster != null &&
                                            (entry.Monster.Metadata ?? string.Empty).Contains("Exile", StringComparison.OrdinalIgnoreCase);
                        bool eligible;
                        bool threatensPartyLeader = false;
                        bool threatensEndangeredAlly = endangeredAlly != null &&
                            endangeredAlly.Position.Distance(entry.Position) <= 45f;
                        bool nearDownedAlly = downedAlly != null &&
                            downedAlly.Position.Distance(entry.Position) <= 55f;
                        // When a teammate is down, keep combat anchored around them so we clear their body and revive immediately.
                        if (downedAlly != null && downedAlly.Position.Distance(entry.Position) > 70f && entry.Distance > 25f)
                            continue;
                        if (isPartyBodyguard)
                        {
                            // Bodyguard carry mode: actively step into LoS/range for EVERY hostile (including 1-2 Normal mobs)
                            // within 95f of the leader (or anywhere in our combat bubble if leader is dead/out of bubble).
                            float distToLeader = (partyLeaderObj != null && !partyLeaderObj.IsDead)
                                ? partyLeaderObj.Position.Distance(entry.Position)
                                : 0f;
                            threatensPartyLeader = partyLeaderObj != null && !partyLeaderObj.IsDead && distToLeader <= 45f;
                            eligible = partyLeaderObj == null || partyLeaderObj.IsDead || distToLeader <= 95f || entry.Distance <= 40f;
                        }
                        else if (threatensEndangeredAlly || nearDownedAlly)
                        {
                            eligible = true;
                        }
                        else
                        {
                            eligible = isDeliriumFogSprint
                                ? IsDeliriumFogSprintPullEligible(entry.Rarity, entry.Distance, isRogueExile)
                                : (entry.Rarity == Rarity.Unique ||
                                   entry.Rarity == Rarity.Rare ||
                                   (entry.Rarity == Rarity.Magic && (!inEndgameMap || entry.Distance <= 45f)) ||
                                   nearActiveWisp ||
                                   LichChaosRoutine.IsMonsterSpiritTouched(entry.Monster));
                            if (!eligible && !isDeliriumFogSprint)
                            {
                                int clusterCount = 0;
                                for (int j = 0; j < eligiblePullPool.Count; j++)
                                {
                                    if (eligiblePullPool[j].Position.Distance(entry.Position) <= 25f)
                                        clusterCount++;
                                }
                                float normalEngageRadius = inEndgameMap ? 18f : 28f;
                                int minCluster = inEndgameMap ? 4 : 3;
                                eligible = hasNearbyRitualBlocker || inActiveAbyss || ZoneExplorerTask.IsActiveRitualArena(myPos) ||
                                           (clusterCount >= minCluster && (!inEndgameMap || entry.Distance <= 65f)) ||
                                           ((!rush || inEndgameMap) && entry.Distance <= normalEngageRadius);
                            }
                        }
                        if (!eligible)
                            continue;

                        int tier = (entry.Rarity >= Rarity.Rare ? 2 : (entry.Rarity == Rarity.Magic ? 1 : 0)) +
                                   (threatensPartyLeader ? 1 : 0) +
                                   ((threatensEndangeredAlly || nearDownedAlly) ? 2 : 0);
                        if (tier < bestTier || (tier == bestTier && entry.Distance >= bestDist))
                            continue;

                        Vector2i walkableEntry = ExilePather.IsWalkable(entry.Position)
                            ? entry.Position
                            : ExilePather.FastWalkablePositionFor(entry.Position, entry.Rarity == Rarity.Unique ? 45 : 20, true);
                        if (walkableEntry == Vector2i.Zero || !ExilePather.PathExistsBetween(myPos, walkableEntry))
                            continue;

                        bestTier = tier;
                        bestDist = entry.Distance;
                        pullTargetPos = walkableEntry;
                        foundPullTarget = true;
                    }
                }

                if (foundPullTarget)
                {
                    Vector2i moveDest = ExilePather.IsWalkable(pullTargetPos)
                        ? pullTargetPos
                        : ExilePather.FastWalkablePositionFor(pullTargetPos, 45, true);
                    if (moveDest == Vector2i.Zero)
                        moveDest = pullTargetPos;
                    if (PlayerMoverManager.Current.MoveTowards(moveDest))
                    {
                        await Coroutine.Sleep(45);
                        return true;
                    }
                }
                else if (endangeredAlly != null &&
                         endangeredAlly.Distance > ReverseBodyguardPeelStopDist &&
                         ShouldInterruptCombatForReverseBodyguard(endangeredAlly.Distance, nearestHostileDist))
                {
                    Vector2i allyPos = endangeredAlly.Position;
                    Vector2i walkableAlly = ExilePather.IsWalkable(allyPos)
                        ? allyPos
                        : ExilePather.FastWalkablePositionFor(allyPos, 24, true);
                    if (walkableAlly != Vector2i.Zero &&
                        ExilePather.PathExistsBetween(myPos, walkableAlly) &&
                        PlayerMoverManager.Current.MoveTowards(walkableAlly))
                    {
                        await Coroutine.Sleep(45);
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool IsInCampaignCorridor(
            Vector2i myPos,
            Vector2i monsterPos,
            Vector2i segStart,
            Vector2i segEnd,
            bool hasActiveSegment,
            Rarity rarity)
        {
            float dist = myPos.Distance(monsterPos);
            if (dist <= 45f)
                return true;
            if (rarity == Rarity.Unique && dist <= 90f)
                return true;
            if (!hasActiveSegment || segStart == segEnd)
                return true;
            return Layer0ExplorationGrid.DistancePointToSegment(monsterPos, segStart, segEnd) <= 35f;
        }

        public static bool IsDeliriumFogSprintPullEligible(Rarity rarity, float distance, bool isRogueExile)
        {
            return (rarity == Rarity.Unique && !isRogueExile) || distance <= 12f;
        }
    }

    // =========================================================================
    // TASK 5: ExpeditionRuneshapeTask â€” Expedition Remnants & Runeshape Tome
    // =========================================================================
}
