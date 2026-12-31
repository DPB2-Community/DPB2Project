using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Common;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.Objects;
using log4net;
using Newtonsoft.Json;

namespace DPB2BotSuite.Bot
{
    /// <summary>
    /// PoE2-native party follower task for co-op / mule leveling.
    /// Uses PartyHud.IsInSameZone, PartyHud.FastGoToZone, and SocialUi.HandlePendingPartyInviteNew.
    /// </summary>
    public sealed class PartyFollowTask : ITask
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static readonly Stopwatch _inviteThrottleSw = new Stopwatch();
        private static readonly Stopwatch _zoneSyncThrottleSw = new Stopwatch();
        private static readonly Stopwatch _moveLogThrottleSw = new Stopwatch();
        private static readonly Stopwatch _portalThrottleSw = new Stopwatch();
        private static readonly Stopwatch _missingLeaderSw = new Stopwatch();
        private static readonly Stopwatch _subFloorTransitionSw = new Stopwatch();
        private static readonly Stopwatch _farLeaderStallSw = new Stopwatch();
        private static readonly Stopwatch _sameZoneFastSyncSw = new Stopwatch();
        private static readonly Stopwatch _liftInteractSw = new Stopwatch();
        private static readonly Random _jitterRng = new Random();
        private static DreamPoeBot.Common.Vector2i _lastKnownLeaderPos;
        private static readonly Stopwatch _lastKnownLeaderSeenSw = new Stopwatch();
        private static int _crossZoneFastGoAttemptsInArea;
        private static readonly Stopwatch _combatTownPortalEscapeSw = new Stopwatch();
        private static DreamPoeBot.Common.Vector2i _lastSubFloorTransPos;
        private static readonly Stopwatch _lastSubFloorTransPosSw = new Stopwatch();
        private static readonly Stopwatch _combatExitBounceSw = new Stopwatch();
        private static int _combatExitBounceCount;
        private static uint _combatExitFromAreaHash;
        private static uint _combatExitPrevAreaHash;
        private static float _farLeaderBestDist = float.MaxValue;
        private static uint _lastKnownLeaderAreaHash;
        private static float _lastLeaderHealthPct = 100f;
        private static readonly Stopwatch _dangerSnapLogSw = new Stopwatch();
        private readonly Stopwatch _leaderAwayInMapSw = new Stopwatch();
        private static string _hideoutPortalPendingKey = string.Empty;
        private static bool _hideoutPortalEnteredTargetMap;
        private static bool _sawLeaderSinceHideoutPortalEntry;
        private static string _hideoutPortalBounceKey = string.Empty;
        private static int _hideoutPortalBounceCount;
        private static string _hideoutPortalFailKey = string.Empty;
        private static int _hideoutPortalFailCount;
        private static readonly Stopwatch _hideoutPortalBounceSw = new Stopwatch();
        private static Vector2i _subZoneApproachTargetPos = Vector2i.Zero;
        private static float _subZoneApproachBestDist = float.MaxValue;
        private static readonly Stopwatch _subZoneApproachProgressSw = new Stopwatch();
        private static readonly HashSet<Vector2i> _failedSubZoneApproachTargets = new HashSet<Vector2i>();

        /// <summary>
        /// True while the follower is actively waiting for a party invite or cross-zone sync with the leader.
        /// Used to suppress spurious LoopWatchdog field-stall checkpoint respawns.
        /// </summary>
        public static bool IsWaitingForLeaderOrInvite { get; private set; }

        public string Name => "PartyFollowTask";
        public string Description => "Follows the configured party leader across zones and portals in PoE2.";
        public string Author => "Antigravity";
        public string Version => "1.0.0";

        public void Start()
        {
            _inviteThrottleSw.Reset();
            _zoneSyncThrottleSw.Reset();
            _moveLogThrottleSw.Reset();
            _portalThrottleSw.Reset();
            _dangerSnapLogSw.Reset();
            _leaderAwayInMapSw.Reset();
            _lastLeaderHealthPct = 100f;
            _lastKnownLeaderAreaHash = 0;
            _hideoutPortalPendingKey = string.Empty;
            _hideoutPortalEnteredTargetMap = false;
            _sawLeaderSinceHideoutPortalEntry = false;
            _hideoutPortalBounceKey = string.Empty;
            _hideoutPortalBounceCount = 0;
            _hideoutPortalFailKey = string.Empty;
            _hideoutPortalFailCount = 0;
            _hideoutPortalBounceSw.Reset();
            _subZoneApproachTargetPos = Vector2i.Zero;
            _subZoneApproachBestDist = float.MaxValue;
            _subZoneApproachProgressSw.Reset();
            _failedSubZoneApproachTargets.Clear();
            ResetZoneFollowState();
            IsWaitingForLeaderOrInvite = false;
        }

        public void Stop()
        {
            _inviteThrottleSw.Reset();
            _zoneSyncThrottleSw.Reset();
            _moveLogThrottleSw.Reset();
            _portalThrottleSw.Reset();
            _dangerSnapLogSw.Reset();
            _leaderAwayInMapSw.Reset();
            _lastLeaderHealthPct = 100f;
            _lastKnownLeaderAreaHash = 0;
            _hideoutPortalPendingKey = string.Empty;
            _hideoutPortalEnteredTargetMap = false;
            _sawLeaderSinceHideoutPortalEntry = false;
            _hideoutPortalBounceKey = string.Empty;
            _hideoutPortalBounceCount = 0;
            _hideoutPortalFailKey = string.Empty;
            _hideoutPortalFailCount = 0;
            _hideoutPortalBounceSw.Reset();
            _subZoneApproachTargetPos = Vector2i.Zero;
            _subZoneApproachBestDist = float.MaxValue;
            _subZoneApproachProgressSw.Reset();
            _failedSubZoneApproachTargets.Clear();
            ResetZoneFollowState();
            IsWaitingForLeaderOrInvite = false;
        }

        private static void ResetZoneFollowState()
        {
            _missingLeaderSw.Reset();
            _subFloorTransitionSw.Reset();
            _farLeaderStallSw.Reset();
            _sameZoneFastSyncSw.Reset();
            _lastSubFloorTransPosSw.Reset();
            _lastKnownLeaderSeenSw.Reset();
            _combatTownPortalEscapeSw.Reset();
            _crossZoneFastGoAttemptsInArea = 0;
            _lastKnownLeaderPos = DreamPoeBot.Common.Vector2i.Zero;
            _lastSubFloorTransPos = DreamPoeBot.Common.Vector2i.Zero;
            _farLeaderBestDist = float.MaxValue;
            _subZoneApproachTargetPos = Vector2i.Zero;
            _subZoneApproachBestDist = float.MaxValue;
            _subZoneApproachProgressSw.Reset();
            _failedSubZoneApproachTargets.Clear();
        }

        public static bool ShouldAttemptSubFloorTransition(
            float distToLeader,
            bool directMoveFailed,
            double noProgressSeconds,
            double sinceLastTransitionSeconds,
            bool hasRanTransitionBefore = false,
            bool hasPreferredArenaOrStairsNearby = false)
        {
            if (hasRanTransitionBefore && sinceLastTransitionSeconds < 5.0)
                return false;
            if (directMoveFailed && hasPreferredArenaOrStairsNearby && distToLeader > 18f)
                return true;
            if (distToLeader <= 150f)
                return false;
            return directMoveFailed || (distToLeader > 300f && noProgressSeconds >= 2.5);
        }

        public static bool IsPreferredSubFloorTransitionName(string transitionName)
        {
            if (string.IsNullOrWhiteSpace(transitionName))
                return false;
            string n = transitionName.Trim().ToLowerInvariant();
            return n.Contains("stair") ||
                   n.Contains("floor") ||
                   n.Contains("level") ||
                   n.Contains("cellar") ||
                   n.Contains("crypt") ||
                   n.Contains("descent") ||
                   n.Contains("upper") ||
                   n.Contains("lower") ||
                   n.Contains("balcony") ||
                   n.Contains("gallery") ||
                   n.Contains("arena");
        }

        public static bool IsRecentlyUsedTransition(
            DreamPoeBot.Common.Vector2i candidatePos,
            DreamPoeBot.Common.Vector2i lastUsedPos,
            double secondsSinceLastUse,
            double cooldownSeconds = 12.0,
            float sameSpotRadius = 25f)
        {
            if (lastUsedPos == DreamPoeBot.Common.Vector2i.Zero || secondsSinceLastUse >= cooldownSeconds)
                return false;
            return candidatePos.Distance(lastUsedPos) <= sameSpotRadius;
        }

        public static string NormalizeHideoutPortalKey(string portalName)
        {
            if (string.IsNullOrWhiteSpace(portalName))
                return string.Empty;
            string s = portalName.Trim();
            if (s.StartsWith("Portal to ", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("Portal to ".Length).Trim();
            int dashIdx = s.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx > 0)
                s = s.Substring(0, dashIdx).Trim();
            s = s.Replace("(Completed)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            return s;
        }

        public static bool ShouldSuppressCombatZoneExitForBounce(
            uint currentAreaHash,
            uint prevAreaHash,
            int bounceCount,
            double elapsedSinceLastExitSec,
            bool isSubZoneExit,
            double windowSeconds = 25.0)
        {
            if (elapsedSinceLastExitSec >= windowSeconds)
                return false;
            if (currentAreaHash != 0 && currentAreaHash == prevAreaHash)
                return true;
            return !isSubZoneExit && bounceCount >= 3;
        }

        public static bool ShouldRecordHideoutMapBounce(
            bool enteredTargetMap,
            bool returnedToHideoutWithoutLeader)
        {
            return enteredTargetMap && returnedToHideoutWithoutLeader;
        }

        public static bool ShouldSuppressHideoutPortalReentry(
            string candidatePortalKey,
            string pausedPortalKey,
            int bounceCountForKey,
            long msSinceLastBounce,
            long cooldownMs = 60_000L,
            int hardMaxBouncesForSameKey = 2)
        {
            if (string.IsNullOrWhiteSpace(candidatePortalKey) ||
                string.IsNullOrWhiteSpace(pausedPortalKey) ||
                !string.Equals(candidatePortalKey, pausedPortalKey, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (bounceCountForKey >= hardMaxBouncesForSameKey)
                return true;

            return bounceCountForKey >= 1 && msSinceLastBounce < cooldownMs;
        }

        public static bool ShouldUsePortalBeforeFastGoToZone(
            bool isHideout,
            bool isTown,
            int failedFastGoAttemptsInArea)
        {
            if (isHideout)
                return true;
            if (isTown && failedFastGoAttemptsInArea >= 1)
                return true;
            return false;
        }

        public static Vector2i SelectFollowDetourCorner(
            Vector2i myPos,
            IReadOnlyList<Vector2i> pathCorners,
            Vector2i finalDest,
            Func<Vector2i, bool> isBlockedOrBlacklisted = null)
        {
            if (pathCorners == null || pathCorners.Count == 0)
                return Vector2i.Zero;

            bool destFar = myPos.Distance(finalDest) > 75f;
            Vector2i fallbackFar = Vector2i.Zero;
            for (int i = pathCorners.Count - 1; i >= 0; i--)
            {
                Vector2i c = pathCorners[i];
                if (c == Vector2i.Zero)
                    continue;
                float dSelf = myPos.Distance(c);
                if (dSelf < 14f)
                    continue;
                if (destFar && c.Distance(finalDest) <= 16f)
                    continue;
                if (isBlockedOrBlacklisted != null && isBlockedOrBlacklisted(c))
                    continue;
                if (dSelf <= 65f)
                    return c;
                fallbackFar = c;
            }
            return fallbackFar;
        }

        public static bool IsAct4BoatDisembarkTransition(
            string currentAreaId,
            string currentAreaName,
            string transitionName,
            string transitionMetadata)
        {
            if (string.IsNullOrWhiteSpace(currentAreaId) ||
                !currentAreaId.StartsWith("G4_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(currentAreaId, "G4_town", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(currentAreaName) &&
                !string.IsNullOrWhiteSpace(transitionName) &&
                string.Equals(transitionName.Trim(), currentAreaName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string meta = transitionMetadata ?? string.Empty;
            return meta.Contains("ShipRopeLadder", StringComparison.OrdinalIgnoreCase) ||
                   meta.Contains("Gangplank", StringComparison.OrdinalIgnoreCase) ||
                   meta.Contains("Disembark", StringComparison.OrdinalIgnoreCase);
        }

        public enum CombatZoneExitKind
        {
            Portal,
            AreaTransition,
            NetworkObjectPortal
        }

        public static bool IsVaalTempleOrIncursionNetworkObjectPortal(
            bool isValid,
            bool isTargetable,
            bool isExcludedEntityType,
            string name,
            string metadata)
        {
            if (!isValid || !isTargetable || isExcludedEntityType)
                return false;

            string n = name ?? string.Empty;
            string m = metadata ?? string.Empty;

            if (n.IndexOf("Console", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("TempleConsole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("TownPortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("MultiplexPortal", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return n.IndexOf("Atziri's Temple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Vaal Ruins", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("IncursionTemple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("VaalTemple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("HubTransition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("TemplePortal", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool TryScoreCombatZoneLeaderExitCandidate(
            CombatZoneExitKind kind,
            bool inHideoutOrTown,
            bool isValid,
            bool isTargetable,
            bool isExcludedEntityType,
            bool isRecentlyUsed,
            string name,
            string metadata,
            bool hasLastKnownLeaderPos,
            double leaderSeenAgoSeconds,
            float distToLastLeaderPos,
            float distToSelf,
            int failedFastGoAttemptsInArea,
            out float score)
        {
            score = float.MaxValue;
            if (inHideoutOrTown || !isValid || !isTargetable || isExcludedEntityType || isRecentlyUsed)
                return false;

            string n = name ?? string.Empty;
            string m = metadata ?? string.Empty;
            bool isTownOrHideoutPortal =
                n.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("TownPortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("MultiplexPortal", StringComparison.OrdinalIgnoreCase) >= 0;

            if (kind == CombatZoneExitKind.NetworkObjectPortal)
            {
                if (!IsVaalTempleOrIncursionNetworkObjectPortal(isValid, isTargetable, isExcludedEntityType, n, m))
                    return false;
            }

            bool isSubZoneExit = !isTownOrHideoutPortal &&
                (IsMatchingSubZoneEntranceCandidate(n, m) ||
                 (n.IndexOf("Console", StringComparison.OrdinalIgnoreCase) < 0 &&
                  m.IndexOf("TempleConsole", StringComparison.OrdinalIgnoreCase) < 0 &&
                  n.IndexOf("AbyssPit", StringComparison.OrdinalIgnoreCase) < 0 &&
                  n.IndexOf("AbyssChest", StringComparison.OrdinalIgnoreCase) < 0 &&
                  (n.IndexOf("Temple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Atziri", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Vaal Ruins", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abyssal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abyss_Depths", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("Incursion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("VaalTemple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("HubTransition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("TemplePortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("AbyssSubAreaTransition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("Abyss_Depths", StringComparison.OrdinalIgnoreCase) >= 0)));

            if (isSubZoneExit ||
                ShouldTakeCombatZoneLeaderExit(inHideoutOrTown, hasLastKnownLeaderPos, leaderSeenAgoSeconds, distToLastLeaderPos, distToSelf, failedFastGoAttemptsInArea))
            {
                float tieBreaker = kind == CombatZoneExitKind.Portal ? 0f : (kind == CombatZoneExitKind.NetworkObjectPortal ? 1f : 2f);
                score = (isSubZoneExit ? (distToSelf * 0.25f) : (hasLastKnownLeaderPos ? distToLastLeaderPos : distToSelf)) + tieBreaker;
                return true;
            }

            return false;
        }

        public readonly struct SubZoneMinimapIconInfo
        {
            public string Name { get; init; }
            public Vector2i Position { get; init; }
        }

        public sealed class LeaderSubZoneAnchor
        {
            public string LeaderCharacterName { get; set; } = string.Empty;
            public uint ParentAreaHash { get; set; }
            public int TransitionX { get; set; }
            public int TransitionY { get; set; }
            public string TransitionName { get; set; } = string.Empty;
            public DateTime TimestampUtc { get; set; }
        }

        public static string GetDefaultLeaderSubZoneAnchorPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DPB2BotSuite",
                "LeaderSubZoneAnchor.json");
        }

        public static bool IsMatchingSubZoneEntranceCandidate(string name, string metadata)
        {
            string n = name ?? string.Empty;
            string m = metadata ?? string.Empty;
            if (n.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Checkpoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("TownPortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("MultiplexPortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Console", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("TempleConsole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("AbyssPit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("AbyssChest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("IncursionEncounter", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return n.IndexOf("Vaal Ruins", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Atziri's Temple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abyssal Depths", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abyss_Depths", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abyssal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("TemplePortal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("IncursionTemple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("VaalTemple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("HubTransition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("AbyssSubAreaTransition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   m.IndexOf("Abyss_Depths", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsSubZoneEntranceForAnchor(string name, string metadata)
            => IsMatchingSubZoneEntranceCandidate(name, metadata);

        public static void RecordLeaderSubZoneEntryAnchor(
            uint parentAreaHash,
            Vector2i transitionPos,
            string transitionName,
            string leaderNameOverride = null,
            string filePathOverride = null)
        {
            try
            {
                if (parentAreaHash == 0 || transitionPos == Vector2i.Zero)
                    return;

                var settings = DPB2CoreSettings.Instance;
                if (leaderNameOverride == null && settings?.BotOperatingMode == BotOperatingMode.PartyFollowLeader)
                    return;

                string leaderName = leaderNameOverride;
                if (string.IsNullOrWhiteSpace(leaderName))
                {
                    try { leaderName = LokiPoe.Me?.Name; } catch { }
                }
                if (string.IsNullOrWhiteSpace(leaderName))
                    return;

                string path = string.IsNullOrWhiteSpace(filePathOverride)
                    ? GetDefaultLeaderSubZoneAnchorPath()
                    : filePathOverride;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var payload = new LeaderSubZoneAnchor
                {
                    LeaderCharacterName = leaderName.Trim(),
                    ParentAreaHash = parentAreaHash,
                    TransitionX = transitionPos.X,
                    TransitionY = transitionPos.Y,
                    TransitionName = transitionName ?? string.Empty,
                    TimestampUtc = DateTime.UtcNow
                };

                string tmp = path + ".tmp." + Environment.ProcessId;
                File.WriteAllText(tmp, JsonConvert.SerializeObject(payload));
                File.Move(tmp, path, overwrite: true);
            }
            catch { }
        }

        public static bool TryResolveValidLeaderSubZoneAnchor(
            LeaderSubZoneAnchor anchor,
            string expectedLeaderName,
            uint currentAreaHash,
            DateTime utcNow,
            out Vector2i anchorPos,
            double maxAgeMinutes = 15.0)
        {
            anchorPos = Vector2i.Zero;
            if (anchor == null ||
                string.IsNullOrWhiteSpace(expectedLeaderName) ||
                currentAreaHash == 0 ||
                anchor.ParentAreaHash != currentAreaHash ||
                !string.Equals(anchor.LeaderCharacterName?.Trim(), expectedLeaderName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            DateTime ts = anchor.TimestampUtc.Kind == DateTimeKind.Utc
                ? anchor.TimestampUtc
                : anchor.TimestampUtc.ToUniversalTime();
            if (ts == default || (utcNow - ts).TotalMinutes > maxAgeMinutes || (ts - utcNow).TotalMinutes > 1.0)
                return false;

            if (anchor.TransitionX == 0 && anchor.TransitionY == 0)
                return false;

            anchorPos = new Vector2i(anchor.TransitionX, anchor.TransitionY);
            return true;
        }

        public static bool TryLoadLeaderSubZoneAnchor(
            string expectedLeaderName,
            uint currentAreaHash,
            out Vector2i anchorPos,
            out string transitionName,
            DateTime? utcNowOverride = null,
            string filePathOverride = null)
        {
            anchorPos = Vector2i.Zero;
            transitionName = string.Empty;
            try
            {
                string path = string.IsNullOrWhiteSpace(filePathOverride)
                    ? GetDefaultLeaderSubZoneAnchorPath()
                    : filePathOverride;
                if (!File.Exists(path))
                    return false;

                var anchor = JsonConvert.DeserializeObject<LeaderSubZoneAnchor>(File.ReadAllText(path));
                if (!TryResolveValidLeaderSubZoneAnchor(
                        anchor,
                        expectedLeaderName,
                        currentAreaHash,
                        utcNowOverride ?? DateTime.UtcNow,
                        out anchorPos))
                {
                    return false;
                }

                transitionName = anchor.TransitionName ?? string.Empty;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TrySelectSubZoneEntranceIconPosition(
            IReadOnlyList<SubZoneMinimapIconInfo> icons,
            Vector2i selfPos,
            Vector2i lastUsedTransitionPos,
            double secondsSinceLastTransitionUse,
            out Vector2i selectedPos,
            Func<Vector2i, bool> isPathReachable = null)
        {
            selectedPos = Vector2i.Zero;
            if (icons == null || icons.Count == 0)
                return false;

            var leagueAnchors = new List<Vector2i>();
            for (int i = 0; i < icons.Count; i++)
            {
                var ic = icons[i];
                if (ic.Position == Vector2i.Zero || string.IsNullOrWhiteSpace(ic.Name))
                    continue;
                string nm = ic.Name;
                if (nm.IndexOf("Checkpoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }
                if (nm.IndexOf("Incursion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Abyss", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    leagueAnchors.Add(ic.Position);
                }
            }

            int bestTier = int.MaxValue;
            float bestDist = float.MaxValue;

            for (int i = 0; i < icons.Count; i++)
            {
                var ic = icons[i];
                if (ic.Position == Vector2i.Zero || string.IsNullOrWhiteSpace(ic.Name))
                    continue;

                string nm = ic.Name.Trim();
                if (nm.IndexOf("Checkpoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (IsRecentlyUsedTransition(ic.Position, lastUsedTransitionPos, secondsSinceLastTransitionUse))
                    continue;

                bool isEntrance = nm.IndexOf("Entrance", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isNamedSubZone =
                    IsMatchingSubZoneEntranceCandidate(nm, string.Empty) ||
                    (nm.IndexOf("Abyss", StringComparison.OrdinalIgnoreCase) >= 0 &&
                     nm.IndexOf("AbyssPit", StringComparison.OrdinalIgnoreCase) < 0 &&
                     nm.IndexOf("AbyssChest", StringComparison.OrdinalIgnoreCase) < 0);

                if (!isEntrance && !isNamedSubZone)
                    continue;

                bool nearLeagueAnchor = false;
                if (isEntrance && leagueAnchors.Count > 0)
                {
                    for (int a = 0; a < leagueAnchors.Count; a++)
                    {
                        if (ic.Position.Distance(leagueAnchors[a]) <= 60f)
                        {
                            nearLeagueAnchor = true;
                            break;
                        }
                    }
                }

                int tier = (isEntrance && nearLeagueAnchor) ? 0
                    : isNamedSubZone ? 1
                    : 2;

                if (isPathReachable != null && !isPathReachable(ic.Position))
                    continue;

                float dist = selfPos.Distance(ic.Position);
                if (tier < bestTier || (tier == bestTier && dist < bestDist))
                {
                    bestTier = tier;
                    bestDist = dist;
                    selectedPos = ic.Position;
                }
            }

            return selectedPos != Vector2i.Zero;
        }

        public static bool ShouldExtendSubZoneWalkGrace(
            float currentDistToEntrance,
            float bestDistToEntrance,
            long noProgressElapsedMs,
            long maxNoProgressMs = 12_000L)
        {
            if (currentDistToEntrance <= 22f)
                return false;
            return currentDistToEntrance < bestDistToEntrance - 15f || noProgressElapsedMs < maxNoProgressMs;
        }

        public static bool ShouldTakeCombatZoneLeaderExit(
            bool inHideoutOrTown,
            bool hasLastKnownLeaderPos,
            double leaderSeenAgoSeconds,
            float exitDistToLastLeaderPos,
            float exitDistToSelf,
            int failedFastGoAttemptsInArea)
        {
            if (inHideoutOrTown)
                return false;
            if (hasLastKnownLeaderPos &&
                leaderSeenAgoSeconds <= 25.0 &&
                exitDistToLastLeaderPos <= 42f &&
                exitDistToSelf <= 140f)
            {
                return true;
            }
            if (failedFastGoAttemptsInArea >= 2 && exitDistToSelf <= 95f)
                return true;
            return false;
        }

        public static int ComputeEffectiveFollowDistance(
            int configuredFollowMax,
            int configuredFollowMin,
            float leaderHealthPct,
            float prevLeaderHealthPct,
            bool rareOrUniqueNearLeader,
            bool nearCoopLiftOrPlatform = false,
            bool hasNearbyHostiles = false)
        {
            // Co-op Trial of Chaos (G3_10) / elevator platforms: both party members must stand on
            // the plinth together (~12f radius) once nearby monsters are cleared so the lift can move.
            if (nearCoopLiftOrPlatform && !hasNearbyHostiles)
                return 10;

            int normalMax = Math.Max(configuredFollowMax, configuredFollowMin + 4);
            // If the leader is already dead (HP <= 0%), do NOT shrink the leash —
            // let CombatTask clear the rare/pack cleanly so ResurrectionTask can revive them.
            if (leaderHealthPct <= 0f)
                return normalMax;

            // Keep ranged carry aggressive: only tighten leash on genuine danger
            // (HP < 40%, sharp >= 12% HP drop, or Rare/Unique nearby), and keep a
            // ranged-friendly 50f band instead of hugging the leader at 22f.
            bool leaderLow = leaderHealthPct < 40f;
            bool leaderTakingDamage = prevLeaderHealthPct > 0f && (leaderHealthPct + 12.0f) < prevLeaderHealthPct;
            if (leaderLow || leaderTakingDamage || rareOrUniqueNearLeader)
                return Math.Min(normalMax, 50);
            return normalMax;
        }

        /// <summary>
        /// Resolves the live bodyguard follow leash so the carry stays tight at the leader's shoulder out of combat (<=38f),
        /// snaps right up to the leader (<=24f) when monsters engage the leader around a corner out of our LoS,
        /// and opens an 85f-95f combat arena leash once we have live targets in range/LoS so PartyFollowTask never yanks
        /// the carry out of casts or boss-mechanic dodges.
        /// </summary>
        public static int ResolveBodyguardFollowLeash(
            int baseFollowMax,
            float leaderHealthPct,
            bool nearCoopLiftOrPlatform,
            bool hasHostileNearLeader,
            bool hasEngageableHostileNearSelf,
            float followerHealthPct = 100f)
        {
            if (nearCoopLiftOrPlatform && !hasHostileNearLeader && !hasEngageableHostileNearSelf)
                return 10;

            if (leaderHealthPct <= 0f)
                return Math.Max(baseFollowMax, 95);

            if (hasEngageableHostileNearSelf)
                return Math.Max(baseFollowMax, 85);

            // Never drag a low-HP follower (< 70%) into melee range of the leader's boss/pack while disengaging.
            if (followerHealthPct > 0f && followerHealthPct < 70f)
                return Math.Max(baseFollowMax, 38);

            if (hasHostileNearLeader)
                return Math.Min(baseFollowMax, 24);

            return Math.Min(baseFollowMax, 38);
        }

        public void Tick() { }
        public MessageResult Message(Message message) => MessageResult.Unprocessed;
        public Task<LogicResult> Logic(Logic logic) => Task.FromResult(LogicResult.Unprovided);

        /// <summary>
        /// Yields back to CombatTask when direct follow movement and intermediate stepping both fail
        /// (e.g. leader died behind a boss forcefield / pillar and the mover blacklisted their corpse),
        /// preventing PartyFollowTask from starving CombatTask during an active fight.
        /// </summary>
        public static bool ShouldYieldStalledFollowToCombat(
            bool moved,
            bool stepped,
            bool hasEngageableHostileNearSelf,
            bool leaderDead,
            float dist,
            int followMax)
        {
            if (moved || stepped)
                return false;
            return hasEngageableHostileNearSelf || (leaderDead && dist <= followMax);
        }

        public async Task<bool> Run()
        {
            if (!BotManager.IsRunning || !LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            var settings = DPB2CoreSettings.Instance;
            if (settings.BotOperatingMode != BotOperatingMode.PartyFollowLeader)
                return false;

            string leaderName = settings.PartyLeaderCharacterName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(leaderName))
                return false;

            if (TradeSellerTask.HasActiveTrade)
                return false;

            if (WaypointTaxiTask.IsTaxiActive)
                return false;

            if (WaypointTaxiTask.IsPostFailureFollowCooldownActive)
            {
                IsWaitingForLeaderOrInvite = true;
                return false;
            }

            // Close accidentally opened WorldUi / AtlasUi in non-town combat zones (e.g. clicking Doryani in Precursor Tower)
            // so movement and dodge-roll are never blocked while following the leader.
            if (LokiPoe.CurrentWorldArea != null && !LokiPoe.CurrentWorldArea.IsTown && !LokiPoe.CurrentWorldArea.IsHideoutArea &&
                (LokiPoe.InGameState.AtlasUi.IsOpened || LokiPoe.InGameState.WorldUi.IsOpened))
            {
                Log.Warn("[PartyFollowTask] Closing stray AtlasUi/WorldUi in combat zone so follower movement is not blocked.");
                await UiEscapeGuard.SafeCloseUiAsync(
                    () => LokiPoe.InGameState.AtlasUi.IsOpened || LokiPoe.InGameState.WorldUi.IsOpened,
                    250, 2, "PartyFollowTask.CloseCombatAtlasOrWorldUi");
                return true;
            }

            // Yield while actively finishing town upgrades, quest rewards, vendor, or stash UIs
            if (LokiPoe.InGameState.NpcDialogUi.IsOpened ||
                LokiPoe.InGameState.RewardUi.IsOpened ||
                LokiPoe.InGameState.StashUi.IsOpened ||
                LokiPoe.InGameState.NPCBuyWindowUi.IsOpened ||
                LokiPoe.InGameState.SkillGemPanelUi.IsOpened ||
                LokiPoe.InGameState.InventoryUi.IsOpened)
            {
                return false;
            }

            // 1. Auto-accept party invite from whitelisted leader
            if (settings.FollowAutoAcceptInvite &&
                (!_inviteThrottleSw.IsRunning || _inviteThrottleSw.ElapsedMilliseconds >= 2000))
            {
                try
                {
                    var invites = LokiPoe.InstanceInfo.PendingPartyInvites;
                    if (invites != null && invites.Count > 0)
                    {
                        _inviteThrottleSw.Restart();
                        bool openedSocialByUs = false;
                        if (!LokiPoe.InGameState.SocialUi.IsOpened)
                        {
                            LokiPoe.Input.SimulateKeyEvent(System.Windows.Forms.Keys.J, true, false, false);
                            await Coroutine.Sleep(40);
                            LokiPoe.Input.SimulateKeyEvent(System.Windows.Forms.Keys.J, false, false, false);
                            openedSocialByUs = true;
                            await Coroutine.Sleep(320);
                        }
                        var invRes = LokiPoe.InGameState.SocialUi.HandlePendingPartyInviteNew(leaderName, true);
                        Log.InfoFormat("[PartyFollowTask] Pending party invite check for leader '{0}' returned {1}.", leaderName, invRes);
                        await Coroutine.Sleep(300);
                        if (openedSocialByUs && LokiPoe.InGameState.SocialUi.IsOpened)
                        {
                            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.SocialUi.IsOpened, 220, 1, "PartyFollowTask.SocialInviteClose");
                        }
                        return true;
                    }
                }
                catch { }
            }

            // 2. Check whether leader is in the same zone
            bool sameZone = false;
            try
            {
                sameZone = LokiPoe.InGameState.PartyHud.IsInSameZone(leaderName);
            }
            catch { }

            uint curAreaHash = 0;
            try { curAreaHash = LokiPoe.LocalData.AreaHash; } catch { }
            if (curAreaHash != _lastKnownLeaderAreaHash)
            {
                _lastKnownLeaderAreaHash = curAreaHash;
                ResetZoneFollowState();
            }

            if (!string.IsNullOrEmpty(_hideoutPortalPendingKey) &&
                LokiPoe.CurrentWorldArea != null &&
                !LokiPoe.CurrentWorldArea.IsHideoutArea &&
                !LokiPoe.CurrentWorldArea.IsTown)
            {
                _hideoutPortalEnteredTargetMap = true;
            }

            var leaderObj = FindLeaderObject(leaderName);
            if (sameZone || leaderObj != null)
            {
                _sawLeaderSinceHideoutPortalEntry = true;
                _hideoutPortalPendingKey = string.Empty;
                _hideoutPortalBounceKey = string.Empty;
                _hideoutPortalBounceCount = 0;
                _hideoutPortalBounceSw.Reset();

                bool inTownOrHideout = LokiPoe.CurrentWorldArea != null &&
                                       (LokiPoe.CurrentWorldArea.IsTown || LokiPoe.CurrentWorldArea.IsHideoutArea);
                if (inTownOrHideout)
                {
                    // Stand completely still in town/hideout when already in the leader's instance
                    // (no chasing between Stash/Vendor/NPCs and no lower-priority wandering).
                    IsWaitingForLeaderOrInvite = true;
                    _missingLeaderSw.Reset();
                    await Coroutine.Sleep(300);
                    return true;
                }

                if (leaderObj == null)
                {
                    // Leader is in same zone per PartyHud, but beyond network bubble range.
                    IsWaitingForLeaderOrInvite = true;
                    if (!_missingLeaderSw.IsRunning)
                        _missingLeaderSw.Restart();

                    if (await TryDisembarkAct4ShipAsync(leaderName, null))
                        return true;

                    if (_lastKnownLeaderPos != DreamPoeBot.Common.Vector2i.Zero &&
                        LokiPoe.Me.Position.Distance(_lastKnownLeaderPos) > 18f &&
                        PlayerMoverManager.Current != null)
                    {
                        PlayerMoverManager.Current.MoveTowards(_lastKnownLeaderPos);
                        if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                        {
                            _moveLogThrottleSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] Leader '{0}' out of bubble — moving to last known pos {1}.",
                                leaderName, _lastKnownLeaderPos);
                        }
                        await Coroutine.Sleep(120);
                        return true;
                    }

                    if (_missingLeaderSw.ElapsedMilliseconds >= 5000 &&
                        (!_zoneSyncThrottleSw.IsRunning || _zoneSyncThrottleSw.ElapsedMilliseconds >= 5000))
                    {
                        _zoneSyncThrottleSw.Restart();
                        try
                        {
                            var res = LokiPoe.InGameState.PartyHud.FastGoToZone(leaderName);
                            Log.InfoFormat("[PartyFollowTask] Leader '{0}' missing in same zone ({1:F1}s) — FastGoToZone returned {2}.",
                                leaderName, _missingLeaderSw.Elapsed.TotalSeconds, res);
                            await Coroutine.Sleep(900);
                            return true;
                        }
                        catch (Exception ex)
                        {
                            Log.WarnFormat("[PartyFollowTask] FastGoToZone('{0}') same-zone recovery warning: {1}", leaderName, ex.Message);
                        }
                    }

                    await Coroutine.Sleep(150);
                    return false;
                }

                _lastKnownLeaderPos = leaderObj.Position;
                _lastKnownLeaderSeenSw.Restart();
                _crossZoneFastGoAttemptsInArea = 0;
                _missingLeaderSw.Reset();

                float leaderHpPct = 100f;
                try
                {
                    if (leaderObj.IsDead)
                    {
                        leaderHpPct = 0f;
                    }
                    else
                    {
                        int curHp = leaderObj.Health;
                        int maxHp = leaderObj.MaxHealth;
                        int curEs = leaderObj.EnergyShield;
                        int maxEs = leaderObj.EnergyShieldMax;
                        long totalMax = (long)maxHp + maxEs;
                        if (maxEs > 0 && totalMax > 0)
                        {
                            // Use combined HP+ES eHP% so Life-reserved ES builds don't permanently trigger Bodyguard snap at 29% HP
                            leaderHpPct = 100f * (curHp + curEs) / totalMax;
                        }
                        else
                        {
                            leaderHpPct = leaderObj.HealthPercent;
                        }
                    }
                }
                catch { }
                bool rareOrUniqueNearLeader = false;
                try
                {
                    rareOrUniqueNearLeader = LokiPoe.ObjectManager.GetObjectsByType<Monster>()
                        .Any(m => m != null && m.IsValid && m.IsAliveHostile && m.IsTargetable &&
                                  (m.Rarity == DreamPoeBot.Loki.Game.GameData.Rarity.Rare ||
                                   m.Rarity == DreamPoeBot.Loki.Game.GameData.Rarity.Unique) &&
                                  m.Position.Distance(leaderObj.Position) <= 55f);
                }
                catch { }

                float dist = leaderObj.Distance;
                bool hasNearbyHostiles = false;
                bool hasHostileNearLeader = false;
                bool hasEngageableHostileNearSelf = false;
                bool nearCoopLift = false;
                try
                {
                    var myPosForScan = LokiPoe.MyPosition;
                    foreach (var m in LokiPoe.ObjectManager.GetObjectsByType<Monster>())
                    {
                        if (m == null || !m.IsValid || !m.IsAliveHostile || !m.IsTargetable || m.CannotDie)
                            continue;
                        if (DPB2BotSuite.Routine.LichChaosRoutine.IsIgnoredDaemonEntity(m) ||
                            DPB2BotSuite.Routine.LichChaosRoutine.IsDamageImmune(m))
                            continue;

                        float dSelf = m.Distance;
                        float dLead = m.Position.Distance(leaderObj.Position);
                        if (dSelf <= 85f || dLead <= 90f)
                            hasNearbyHostiles = true;
                        if (dLead <= 90f)
                            hasHostileNearLeader = true;
                        if (!hasEngageableHostileNearSelf && dSelf <= 68f)
                        {
                            DreamPoeBot.Common.Vector2i hit;
                            if (dSelf <= 26f ||
                                DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.CanObjectSee(myPosForScan, m.Position, out hit, true))
                            {
                                hasEngageableHostileNearSelf = true;
                            }
                        }
                    }

                    string areaId = LokiPoe.CurrentWorldArea?.Id ?? string.Empty;
                    bool isTrialZone = string.Equals(areaId, "G3_10", StringComparison.OrdinalIgnoreCase);
                    // In Trial of Chaos (G3_10), corridors lead directly onto EntranceDescendOnce elevators
                    // that drop immediately when the first player steps on them. Keep tight 10f follow
                    // throughout G3_10 whenever out of combat so both characters board every lift together.
                    nearCoopLift = isTrialZone || LokiPoe.ObjectManager.Objects
                        .Any(o => o != null && o.IsValid &&
                                  o.Position.Distance(leaderObj.Position) <= 32f &&
                                  !string.IsNullOrEmpty(o.Metadata) &&
                                  (o.Metadata.Contains("LiftPlatform", StringComparison.OrdinalIgnoreCase) ||
                                   o.Metadata.Contains("LiftMovementController", StringComparison.OrdinalIgnoreCase) ||
                                   o.Metadata.Contains("LiftButton", StringComparison.OrdinalIgnoreCase)));
                }
                catch { }

                int baseFollowMax = ComputeEffectiveFollowDistance(
                    settings.FollowDistance,
                    settings.FollowMinDistance,
                    leaderHpPct,
                    _lastLeaderHealthPct,
                    rareOrUniqueNearLeader,
                    nearCoopLift,
                    hasNearbyHostiles);
                float followerHpPct = 100f;
                try { followerHpPct = LokiPoe.Me?.HealthPercent ?? 100f; } catch { }
                int followMax = ResolveBodyguardFollowLeash(
                    baseFollowMax,
                    leaderHpPct,
                    nearCoopLift,
                    hasHostileNearLeader,
                    hasEngageableHostileNearSelf,
                    followerHpPct);
                bool leaderHealthy = leaderHpPct >= 75f;
                bool followerDisengaging = followerHpPct > 0f && followerHpPct < 70f;
                // Don't drag a squishy follower inside FollowDistance (e.g. 24f) into explosions when the leader is healthy or follower is low HP.
                if (!nearCoopLift && (leaderHealthy || followerDisengaging) && followMax < settings.FollowDistance && (hasHostileNearLeader || rareOrUniqueNearLeader))
                    followMax = settings.FollowDistance;
                bool liftTightSnap = nearCoopLift && !hasNearbyHostiles;
                bool aggroCornerSnap = !leaderHealthy && !followerDisengaging && hasHostileNearLeader && !hasEngageableHostileNearSelf && leaderHpPct > 0f;
                bool dangerSnapActive = !liftTightSnap && !leaderHealthy && !followerDisengaging && (aggroCornerSnap || baseFollowMax < Math.Max(settings.FollowDistance, settings.FollowMinDistance + 4));
                _lastLeaderHealthPct = leaderHpPct > 0f ? leaderHpPct : _lastLeaderHealthPct;

                if (dangerSnapActive && (!_dangerSnapLogSw.IsRunning || _dangerSnapLogSw.ElapsedMilliseconds >= 4000))
                {
                    _dangerSnapLogSw.Restart();
                    Log.InfoFormat("[PartyFollowTask] Bodyguard snap active (leaderHP={0:F0}%, cornerSnap={1}, rareOrUnique={2}, leash={3}f, dist={4:F1}).",
                        leaderHpPct, aggroCornerSnap, rareOrUniqueNearLeader, followMax, dist);
                }

                bool disconnectedFromLeader = false;
                try
                {
                    disconnectedFromLeader = !DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(
                        LokiPoe.MyPosition,
                        leaderObj.Position);
                }
                catch { }

                if (disconnectedFromLeader)
                {
                    if (await TryDisembarkAct4ShipAsync(leaderName, leaderObj))
                        return true;

                    double sinceArenaSec = _subFloorTransitionSw.IsRunning ? _subFloorTransitionSw.Elapsed.TotalSeconds : 0.0;
                    var disconnectedTrans = FindBestSubFloorTransition();
                    bool hasPreferredNearby = disconnectedTrans != null && IsPreferredSubFloorTransitionName(disconnectedTrans.Name);
                    if (disconnectedTrans != null &&
                        ShouldAttemptSubFloorTransition(dist, true, 0.0, sinceArenaSec, _subFloorTransitionSw.IsRunning, hasPreferredNearby))
                    {
                        return await NavigateToSubFloorTransitionAsync(disconnectedTrans, leaderName, dist);
                    }
                }

                if (dist <= followMax && (!disconnectedFromLeader || (leaderHpPct <= 0f && hasEngageableHostileNearSelf)))
                {
                    // Keep waiting flag set so LoopWatchdog does not fire false checkpoint respawns
                    // while the follower is parked beside an idle/stopped leader.
                    _farLeaderStallSw.Reset();
                    _farLeaderBestDist = float.MaxValue;
                    IsWaitingForLeaderOrInvite = true;
                    return false; // Close enough (or leader dead during active fight) — let CombatTask / LootTask run
                }

                // Track whether we are making progress closing distance to a far same-zone leader
                // (detects multi-floor zones like Ogham Manor even when MoveTowards returns true due to unstuck rolls).
                if (dist > 300f)
                {
                    if (!_farLeaderStallSw.IsRunning || dist + 25f < _farLeaderBestDist)
                    {
                        _farLeaderBestDist = dist;
                        _farLeaderStallSw.Restart();
                    }
                }
                else
                {
                    _farLeaderStallSw.Reset();
                    _farLeaderBestDist = float.MaxValue;
                }

                IsWaitingForLeaderOrInvite = false;
                if (PlayerMoverManager.Current != null)
                {
                    var dest = leaderObj.Position;
                    // Apply a small natural formation offset so multiple followers don't stack on one pixel
                    if (settings.FollowMinDistance > 0 && dist > followMax + 4f)
                    {
                        var myPos = LokiPoe.Me.Position;
                        int dx = myPos.X - dest.X;
                        int dy = myPos.Y - dest.Y;
                        float len = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (len > 1f)
                        {
                            float maxStandOff = liftTightSnap ? 4f : (dangerSnapActive ? 10f : 22f);
                            float standOff = liftTightSnap ? 4f : Math.Clamp(settings.FollowMinDistance, 5, (int)maxStandOff);
                            dest = new DreamPoeBot.Common.Vector2i(
                                dest.X + (int)(dx / len * standOff),
                                dest.Y + (int)(dy / len * standOff));
                        }
                    }

                    // Check proactive multi-floor transition recovery when stalled far away (even before MoveTowards returns false)
                    double noProgressSec = _farLeaderStallSw.IsRunning ? _farLeaderStallSw.Elapsed.TotalSeconds : 0.0;
                    double sinceTransSec = _subFloorTransitionSw.IsRunning ? _subFloorTransitionSw.Elapsed.TotalSeconds : 0.0;
                    if (ShouldAttemptSubFloorTransition(dist, false, noProgressSec, sinceTransSec, _subFloorTransitionSw.IsRunning))
                    {
                        var proactiveTrans = FindBestSubFloorTransition();
                        if (proactiveTrans != null)
                        {
                            return await NavigateToSubFloorTransitionAsync(proactiveTrans, leaderName, dist);
                        }
                    }

                    // Mirror leader checkpoint warps: if leader is >=220f away and a checkpoint is nearby,
                    // reuse ZoneExplorerTask's CheckpointUi fast-travel instead of sprinting 300-600f on foot.
                    if (dist >= 220f && !hasEngageableHostileNearSelf && !nearCoopLift &&
                        await ZoneExplorerTask.TryFastTravelViaNearbyCheckpointAsync(leaderObj.Position))
                    {
                        return true;
                    }

                    bool moved = PlayerMoverManager.Current.MoveTowards(dest);
                    if (!moved && nearCoopLift)
                    {
                        // Trial of Chaos LiftBlocking TriggerableBlockages flip IsOpened dynamically without changing AreaHash;
                        // force an ExilePather reload so newly opened lift gates become pathable immediately, and if still
                        // separated by a lift gate, call LiftButton / step onto LiftPlatformLarge to reunite with the leader.
                        try { DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.Reload(true); } catch { }
                        moved = PlayerMoverManager.Current.MoveTowards(dest);
                        if (!moved && await TryRecoverViaTrialLiftAsync(leaderName, dist))
                            return true;
                    }
                    if (!moved)
                    {
                        if (await TryDisembarkAct4ShipAsync(leaderName, leaderObj))
                            return true;

                        // Multi-floor same-zone recovery (e.g. Ogham Manor Stairs / Boss Arena gate):
                        // If the leader is separated in the same AreaId and direct pathing fails,
                        // take a nearby AreaTransition (Arena/stairs/door) instead of walking into the gap.
                        var subFloorTrans = FindBestSubFloorTransition();
                        bool hasPreferredTrans = subFloorTrans != null && IsPreferredSubFloorTransitionName(subFloorTrans.Name);
                        if (subFloorTrans != null &&
                            ShouldAttemptSubFloorTransition(dist, true, noProgressSec, sinceTransSec, _subFloorTransitionSw.IsRunning, hasPreferredTrans))
                        {
                            return await NavigateToSubFloorTransitionAsync(subFloorTrans, leaderName, dist);
                        }

                        // Mover returned false (e.g., leader's far tile is blacklisted across a river/cliff).
                        // First query ExilePather A* path to follow walkable bridge/detour corners instead of straight-line interpolation!
                        var myPos = LokiPoe.Me.Position;
                        bool stepped = false;
                        try
                        {
                            var bridgeTarget = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(dest)
                                ? dest
                                : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(dest, 24, true);
                            if (bridgeTarget != DreamPoeBot.Common.Vector2i.Zero)
                            {
                                var astarCmd = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FindPath(myPos, bridgeTarget, true);
                                if (astarCmd.Success && astarCmd.Path != null && astarCmd.Path.Count > 1)
                                {
                                    var detourCorner = SelectFollowDetourCorner(myPos, astarCmd.Path, dest);
                                    if (detourCorner != DreamPoeBot.Common.Vector2i.Zero &&
                                        PlayerMoverManager.Current.MoveTowards(detourCorner))
                                    {
                                        stepped = true;
                                        if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                                        {
                                            _moveLogThrottleSw.Restart();
                                            Log.InfoFormat("[PartyFollowTask] Direct path to '{0}' stalled (dist={1:F1}); following A* bridge detour corner {2} (pathNodes={3}).",
                                                leaderName, dist, detourCorner, astarCmd.Path.Count);
                                        }
                                    }
                                }
                            }
                        }
                        catch { }

                        if (!stepped)
                        {
                            foreach (float frac in new[] { 0.35f, 0.2f, 0.55f })
                            {
                                var mid = new DreamPoeBot.Common.Vector2i(
                                    myPos.X + (int)((dest.X - myPos.X) * frac),
                                    myPos.Y + (int)((dest.Y - myPos.Y) * frac));
                                var midWalk = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(mid)
                                    ? mid
                                    : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(mid, 40, true);
                                if (midWalk != DreamPoeBot.Common.Vector2i.Zero &&
                                    midWalk.Distance(myPos) > 12f &&
                                    DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(myPos, midWalk) &&
                                    PlayerMoverManager.Current.MoveTowards(midWalk))
                                {
                                    stepped = true;
                                    if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                                    {
                                        _moveLogThrottleSw.Restart();
                                        Log.InfoFormat("[PartyFollowTask] Direct path to '{0}' stalled (dist={1:F1}); stepping via intermediate {2}.",
                                            leaderName, dist, midWalk);
                                    }
                                    break;
                                }
                            }
                        }
                        // Only attempt same-zone FastGoToZone rarely (25s cooldown) when far away with no stairs,
                        // because it blocks ~1.4s and returns None when already inside the same instance.
                        if (!stepped && dist > 400f &&
                            (!_sameZoneFastSyncSw.IsRunning || _sameZoneFastSyncSw.ElapsedMilliseconds >= 25000))
                        {
                            _sameZoneFastSyncSw.Restart();
                            try
                            {
                                var syncRes = LokiPoe.InGameState.PartyHud.FastGoToZone(leaderName);
                                Log.InfoFormat("[PartyFollowTask] Same-zone fallback FastGoToZone('{0}') at dist={1:F1} -> {2}.",
                                    leaderName, dist, syncRes);
                                await Coroutine.Sleep(800);
                            }
                            catch (Exception ex)
                            {
                                Log.WarnFormat("[PartyFollowTask] Same-zone FastGoToZone fallback warning: {0}", ex.Message);
                            }
                        }
                        if (ShouldYieldStalledFollowToCombat(moved, stepped, hasEngageableHostileNearSelf, leaderHpPct <= 0f, dist, followMax))
                        {
                            if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                            {
                                _moveLogThrottleSw.Restart();
                                Log.WarnFormat("[PartyFollowTask] Path to '{0}' stalled (dist={1:F1}, leaderHP={2:F0}%, engageableHostile={3}); yielding to CombatTask instead of starving the tick.",
                                    leaderName, dist, leaderHpPct, hasEngageableHostileNearSelf);
                            }
                            return false;
                        }
                        await Coroutine.Sleep(150);
                        return true;
                    }
                    if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                    {
                        _moveLogThrottleSw.Restart();
                        Log.InfoFormat("[PartyFollowTask] Following leader '{0}' (dist={1:F1}, max={2}).",
                            leaderName, dist, followMax);
                    }
                    await Coroutine.Sleep(100);
                    return true;
                }

                return false;
            }

            // 2b. If not currently in a party at all, skip FastGoToZone spam (wait for invite / town hold)
            int partyCount = 0;
            try { partyCount = LokiPoe.InstanceInfo.PartyMembers?.Count ?? 0; } catch { }
            if (partyCount < 2)
            {
                IsWaitingForLeaderOrInvite = true;
                if (!_zoneSyncThrottleSw.IsRunning || _zoneSyncThrottleSw.ElapsedMilliseconds >= 10000)
                {
                    _zoneSyncThrottleSw.Restart();
                    Log.InfoFormat("[PartyFollowTask] Not currently in a party (PartyMembers={0}); waiting for invite from '{1}' without calling FastGoToZone.", partyCount, leaderName);
                }
                await Coroutine.Sleep(350);
                return true;
            }

            // 3. Leader is in a different zone — mark waiting so LoopWatchdog won't fire false field-stall respawns.
            IsWaitingForLeaderOrInvite = true;

            bool inHideoutOrTown = LokiPoe.CurrentWorldArea != null &&
                                   (LokiPoe.CurrentWorldArea.IsHideoutArea || LokiPoe.CurrentWorldArea.IsTown);

            // 3a. Combat-zone exit follow: when a human/bot leader leaves a combat zone via a Portal or AreaTransition
            // (where FastGoToZone from inside a combat zone may return None without warping), follow through the exact
            // Portal or AreaTransition at _lastKnownLeaderPos (or nearby exit after >=2 failed FastGoToZone attempts).
            if (!inHideoutOrTown)
            {
                bool hasLastPos = _lastKnownLeaderPos != DreamPoeBot.Common.Vector2i.Zero;
                double seenAgoSec = _lastKnownLeaderSeenSw.IsRunning ? _lastKnownLeaderSeenSw.Elapsed.TotalSeconds : double.MaxValue;
                double lastTransAge = _lastSubFloorTransPosSw.IsRunning ? _lastSubFloorTransPosSw.Elapsed.TotalSeconds : double.MaxValue;

                NetworkObject bestExit = null;
                float bestScore = float.MaxValue;
                try
                {
                    foreach (var p in LokiPoe.ObjectManager.GetObjectsByType<Portal>())
                    {
                        if (p == null) continue;
                        float dLeader = hasLastPos ? p.Position.Distance(_lastKnownLeaderPos) : float.MaxValue;
                        if (TryScoreCombatZoneLeaderExitCandidate(
                                CombatZoneExitKind.Portal,
                                false,
                                p.IsValid,
                                p.IsTargetable,
                                isExcludedEntityType: false,
                                isRecentlyUsed: false,
                                p.Name,
                                p.Metadata,
                                hasLastPos,
                                seenAgoSec,
                                dLeader,
                                p.Distance,
                                _crossZoneFastGoAttemptsInArea,
                                out float score) &&
                            score < bestScore)
                        {
                            bestScore = score;
                            bestExit = p;
                        }
                    }
                    foreach (var t in LokiPoe.ObjectManager.GetObjectsByType<AreaTransition>())
                    {
                        if (t == null) continue;
                        bool recentlyUsed = IsRecentlyUsedTransition(t.Position, _lastSubFloorTransPos, lastTransAge);
                        float dLeader = hasLastPos ? t.Position.Distance(_lastKnownLeaderPos) : float.MaxValue;
                        if (TryScoreCombatZoneLeaderExitCandidate(
                                CombatZoneExitKind.AreaTransition,
                                false,
                                t.IsValid,
                                t.IsTargetable,
                                isExcludedEntityType: false,
                                recentlyUsed,
                                t.Name,
                                t.Metadata,
                                hasLastPos,
                                seenAgoSec,
                                dLeader,
                                t.Distance,
                                _crossZoneFastGoAttemptsInArea,
                                out float score) &&
                            score < bestScore)
                        {
                            bestScore = score;
                            bestExit = t;
                        }
                    }
                    foreach (var obj in LokiPoe.ObjectManager.Objects)
                    {
                        if (obj == null || obj is Portal || obj is AreaTransition) continue;
                        bool isExcluded = obj is Monster || obj is Effect || obj is Npc || obj is WorldItem || obj is Player || obj is Chest;
                        bool recentlyUsed = IsRecentlyUsedTransition(obj.Position, _lastSubFloorTransPos, lastTransAge);
                        float dLeader = hasLastPos ? obj.Position.Distance(_lastKnownLeaderPos) : float.MaxValue;
                        if (TryScoreCombatZoneLeaderExitCandidate(
                                CombatZoneExitKind.NetworkObjectPortal,
                                false,
                                obj.IsValid,
                                obj.IsTargetable,
                                isExcluded,
                                recentlyUsed,
                                obj.Name,
                                obj.Metadata,
                                hasLastPos,
                                seenAgoSec,
                                dLeader,
                                obj.Distance,
                                _crossZoneFastGoAttemptsInArea,
                                out float score) &&
                            score < bestScore)
                        {
                            bestScore = score;
                            bestExit = obj;
                        }
                    }
                }
                catch { }

                if (bestExit != null)
                {
                    bool isNetworkObjPortal = !(bestExit is Portal) && !(bestExit is AreaTransition);
                    float interactDist = isNetworkObjPortal ? 22f : 18f;
                    if (bestExit.Distance > interactDist && PlayerMoverManager.Current != null)
                    {
                        var walkPos = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(bestExit.Position)
                            ? bestExit.Position
                            : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(bestExit.Position, 25, true);
                        if (walkPos == DreamPoeBot.Common.Vector2i.Zero)
                            walkPos = bestExit.Position;
                        if (bestExit.Distance < _subZoneApproachBestDist - 15f || _subZoneApproachTargetPos != bestExit.Position)
                        {
                            _subZoneApproachTargetPos = bestExit.Position;
                            _subZoneApproachBestDist = bestExit.Distance;
                            _subZoneApproachProgressSw.Restart();
                            if (_leaderAwayInMapSw.IsRunning)
                                _leaderAwayInMapSw.Restart();
                        }
                        PlayerMoverManager.Current.MoveTowards(walkPos);
                        if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 3000)
                        {
                            _moveLogThrottleSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] Leader '{0}' left combat zone — moving to exit '{1}' (dist={2:F1}).",
                                leaderName, bestExit.Name, bestExit.Distance);
                        }
                        await Coroutine.Sleep(150);
                        return true;
                    }

                    // Bounce guard: only suppress actual A <-> B ping-pong bounces, NOT legitimate one-way sub-zone chains
                    // (e.g. Map -> Vaal Ruins -> Atziri's Temple -> Vaal Ruins -> Map).
                    uint curHash = LokiPoe.LocalData.AreaHash;
                    string curAreaId = LokiPoe.CurrentWorldArea?.Id ?? string.Empty;
                    string curAreaName = LokiPoe.CurrentWorldArea?.Name ?? string.Empty;
                    bool exitIsSubZone = IsMatchingSubZoneEntranceCandidate(bestExit.Name, bestExit.Metadata) ||
                                         string.Equals(curAreaId, "IncursionTemple", StringComparison.OrdinalIgnoreCase) ||
                                         curAreaId.Contains("Abyss_Depths", StringComparison.OrdinalIgnoreCase) ||
                                         curAreaName.Contains("Abyssal Depths", StringComparison.OrdinalIgnoreCase);
                    if (_combatExitBounceSw.IsRunning &&
                        ShouldSuppressCombatZoneExitForBounce(
                            curHash,
                            _combatExitPrevAreaHash,
                            _combatExitBounceCount,
                            _combatExitBounceSw.Elapsed.TotalSeconds,
                            exitIsSubZone))
                    {
                        Log.WarnFormat("[PartyFollowTask] Combat-zone exit bounce detected (AreaHash=0x{0:X}, bounces={1}) — suppressing transition '{2}' and using FastGoToZone/TownPortal instead.",
                            curHash, _combatExitBounceCount, bestExit.Name);
                        bestExit = null;
                    }
                    else if (!_combatExitBounceSw.IsRunning || _combatExitBounceSw.Elapsed.TotalSeconds >= 25.0)
                    {
                        _combatExitBounceCount = 0;
                    }

                    if (bestExit != null)
                    {
                        _combatExitPrevAreaHash = _combatExitFromAreaHash;
                        _combatExitFromAreaHash = curHash;
                        _combatExitBounceCount++;
                        _combatExitBounceSw.Restart();

                        if (bestExit is AreaTransition)
                        {
                            _lastSubFloorTransPos = bestExit.Position;
                            _lastSubFloorTransPosSw.Restart();
                        }
                        Log.InfoFormat("[PartyFollowTask] Leader '{0}' left combat zone — taking exit '{1}' (Type={2}) to follow.",
                            leaderName, bestExit.Name, bestExit.GetType().Name);
                        if (await ZoneExplorerTask.TryConfirmIncursionTempleLeaveDialogIfOpenAsync(curHash, "PartyFollowTask"))
                            return true;
                        await Coroutines.FinishCurrentAction(true);
                        await Coroutines.InteractWith(bestExit, false);
                        for (int w = 0; w < 6; w++)
                        {
                            await Coroutine.Sleep(150);
                            if (await ZoneExplorerTask.TryConfirmIncursionTempleLeaveDialogIfOpenAsync(curHash, "PartyFollowTask"))
                            {
                                if (!LokiPoe.IsInGame || LokiPoe.StateManager.IsAreaLoadingStateActive || LokiPoe.LocalData.AreaHash != curHash)
                                {
                                    if (isNetworkObjPortal)
                                    {
                                        _lastSubFloorTransPos = bestExit.Position;
                                        _lastSubFloorTransPosSw.Restart();
                                    }
                                    break;
                                }
                            }
                            if (!LokiPoe.IsInGame || LokiPoe.StateManager.IsAreaLoadingStateActive || LokiPoe.LocalData.AreaHash != curHash)
                            {
                                if (isNetworkObjPortal)
                                {
                                    _lastSubFloorTransPos = bestExit.Position;
                                    _lastSubFloorTransPosSw.Restart();
                                }
                                break;
                            }
                        }
                        return true;
                    }
                }
                else if (PlayerMoverManager.Current != null)
                {
                    // 3a-bis. When the sub-zone entrance is outside ObjectManager bubble (>260f), locate it via MinimapIcons or cross-slot LeaderSubZoneAnchor.
                    Vector2i selfPos = LokiPoe.MyPosition;
                    Vector2i subZoneDest = Vector2i.Zero;
                    string subZoneSource = null;

                    try
                    {
                        var rawIcons = LokiPoe.InstanceInfo.MinimapIcons;
                        if (rawIcons != null && rawIcons.Count > 0)
                        {
                            var iconInfos = new List<SubZoneMinimapIconInfo>(rawIcons.Count);
                            foreach (var mi in rawIcons)
                            {
                                if (mi?.MinimapIcon == null || mi.LastSeenPosition == Vector2i.Zero)
                                    continue;
                                iconInfos.Add(new SubZoneMinimapIconInfo
                                {
                                    Name = mi.MinimapIcon.Name ?? string.Empty,
                                    Position = mi.LastSeenPosition
                                });
                            }

                            if (TrySelectSubZoneEntranceIconPosition(
                                    iconInfos,
                                    selfPos,
                                    _lastSubFloorTransPos,
                                    lastTransAge,
                                    out Vector2i iconTarget,
                                    pos =>
                                    {
                                        if (_failedSubZoneApproachTargets.Any(f => f.Distance(pos) <= 40f))
                                            return false;
                                        var wp = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(pos)
                                            ? pos
                                            : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(pos, 25, true);
                                        return wp != Vector2i.Zero &&
                                               DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(selfPos, wp);
                                    }))
                            {
                                subZoneDest = iconTarget;
                                subZoneSource = "MinimapIcon";
                            }
                        }
                    }
                    catch { }

                    if (subZoneDest == Vector2i.Zero &&
                        TryLoadLeaderSubZoneAnchor(leaderName, curAreaHash, out Vector2i anchorTarget, out string anchorName) &&
                        !IsRecentlyUsedTransition(anchorTarget, _lastSubFloorTransPos, lastTransAge) &&
                        !_failedSubZoneApproachTargets.Any(f => f.Distance(anchorTarget) <= 40f))
                    {
                        try
                        {
                            var wp = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(anchorTarget)
                                ? anchorTarget
                                : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(anchorTarget, 25, true);
                            if (wp != Vector2i.Zero &&
                                DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(selfPos, wp))
                            {
                                subZoneDest = anchorTarget;
                                subZoneSource = string.IsNullOrEmpty(anchorName) ? "LeaderAnchor" : $"LeaderAnchor:{anchorName}";
                            }
                        }
                        catch { }
                    }

                    if (subZoneDest != Vector2i.Zero)
                    {
                        float curDist = selfPos.Distance(subZoneDest);
                        if (_subZoneApproachTargetPos == Vector2i.Zero || _subZoneApproachTargetPos.Distance(subZoneDest) > 40f)
                        {
                            _subZoneApproachTargetPos = subZoneDest;
                            _subZoneApproachBestDist = curDist;
                            _subZoneApproachProgressSw.Restart();
                        }
                        else if (curDist < _subZoneApproachBestDist - 15f)
                        {
                            _subZoneApproachBestDist = curDist;
                            _subZoneApproachProgressSw.Restart();
                            if (_leaderAwayInMapSw.IsRunning)
                                _leaderAwayInMapSw.Restart();
                        }

                        long noProgressMs = _subZoneApproachProgressSw.IsRunning ? _subZoneApproachProgressSw.ElapsedMilliseconds : 0;
                        if (ShouldExtendSubZoneWalkGrace(curDist, _subZoneApproachBestDist, noProgressMs))
                        {
                            if (_leaderAwayInMapSw.IsRunning)
                                _leaderAwayInMapSw.Restart();
                            var walkDest = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(subZoneDest)
                                ? subZoneDest
                                : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(subZoneDest, 25, true);
                            if (walkDest == Vector2i.Zero)
                                walkDest = subZoneDest;

                            if (PlayerMoverManager.Current.MoveTowards(walkDest))
                            {
                                if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 3000)
                                {
                                    _moveLogThrottleSw.Restart();
                                    Log.InfoFormat("[PartyFollowTask] Walking toward distant sub-zone entrance @ {0} (dist={1:F0}, source={2}) to follow '{3}'.",
                                        subZoneDest, curDist, subZoneSource, leaderName);
                                }
                                await Coroutine.Sleep(150);
                                return true;
                            }
                        }
                        else if (curDist > 22f && noProgressMs >= 12_000)
                        {
                            _failedSubZoneApproachTargets.Add(subZoneDest);
                            _subZoneApproachTargetPos = Vector2i.Zero;
                            _subZoneApproachProgressSw.Reset();
                        }
                    }
                }

                // 3b. If FastGoToZone failed >= 3 times from this combat zone without changing AreaHash,
                // open our own Town Portal so we reach Town where FastGoToZone works reliably.
                if (_crossZoneFastGoAttemptsInArea >= 3 &&
                    (!_combatTownPortalEscapeSw.IsRunning || _combatTownPortalEscapeSw.Elapsed.TotalSeconds >= 12.0))
                {
                    bool anyCloseHostile = false;
                    try
                    {
                        anyCloseHostile = LokiPoe.ObjectManager.GetObjectsByType<Monster>()
                            .Any(m => m != null && m.IsValid && m.IsAliveHostile && m.IsTargetable && m.Distance <= 35f &&
                                      !DPB2BotSuite.Routine.LichChaosRoutine.IsIgnoredDaemonEntity(m));
                    }
                    catch { }

                    if (!anyCloseHostile)
                    {
                        _combatTownPortalEscapeSw.Restart();
                        try
                        {
                            var portalSkill = LokiPoe.InGameState.SkillBarHud.Skills?
                                .FirstOrDefault(s => s != null && string.Equals(s.InternalId, "BasicTownPortal", StringComparison.OrdinalIgnoreCase));
                            if (portalSkill != null && portalSkill.Slot >= 0)
                            {
                                LokiPoe.ProcessHookManager.ClearAllKeyStates();
                                var useRes = LokiPoe.InGameState.SkillBarHud.Use(portalSkill.Slot, false, false);
                                Log.InfoFormat("[PartyFollowTask] FastGoToZone stalled {0}x in combat zone — casting BasicTownPortal (slot={1} -> {2}) to sync from Town.",
                                    _crossZoneFastGoAttemptsInArea, portalSkill.Slot, useRes);
                                await Coroutine.Sleep(2700);
                                var spawnedPortal = LokiPoe.ObjectManager.GetObjectsByType<Portal>()
                                    .Where(p => p != null && p.IsValid && p.IsTargetable && p.Distance <= 45f)
                                    .OrderBy(p => p.Distance)
                                    .FirstOrDefault();
                                if (spawnedPortal != null)
                                {
                                    await Coroutines.InteractWith(spawnedPortal, false);
                                    await Coroutine.Sleep(1000);
                                    return true;
                                }
                            }
                            else if (portalSkill != null)
                            {
                                Log.DebugFormat("[PartyFollowTask] FastGoToZone stalled {0}x in combat zone — BasicTownPortal is not bound to a skill bar slot (slot={1}); skipping InvalidSlot cast.",
                                    _crossZoneFastGoAttemptsInArea, portalSkill.Slot);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.WarnFormat("[PartyFollowTask] Combat-zone Town Portal fallback warning: {0}", ex.Message);
                        }
                    }
                }
            }

            // Opsec/anti-spam backoff: never hammer FastGoToZone every 3.5s when it keeps returning None
            long fastGoCooldownMs = _crossZoneFastGoAttemptsInArea >= 3 ? 25000 : (_crossZoneFastGoAttemptsInArea >= 1 ? 10000 : 3500);

            bool isHideout = LokiPoe.CurrentWorldArea != null && LokiPoe.CurrentWorldArea.IsHideoutArea;
            bool isTown = LokiPoe.CurrentWorldArea != null && LokiPoe.CurrentWorldArea.IsTown;
            if (isHideout && !string.IsNullOrEmpty(_hideoutPortalPendingKey))
            {
                if (ShouldRecordHideoutMapBounce(_hideoutPortalEnteredTargetMap, !_sawLeaderSinceHideoutPortalEntry))
                {
                    if (string.Equals(_hideoutPortalBounceKey, _hideoutPortalPendingKey, StringComparison.OrdinalIgnoreCase))
                        _hideoutPortalBounceCount++;
                    else
                    {
                        _hideoutPortalBounceKey = _hideoutPortalPendingKey;
                        _hideoutPortalBounceCount = 1;
                    }
                    _hideoutPortalBounceSw.Restart();
                    Log.WarnFormat("[PartyFollowTask] Bounced back to Hideout from '{0}' without locating leader '{1}' (bounce #{2}) — pausing Hideout->Map portal re-entry to prevent portal burn.",
                        _hideoutPortalBounceKey, leaderName, _hideoutPortalBounceCount);
                }
                _hideoutPortalPendingKey = string.Empty;
                _hideoutPortalEnteredTargetMap = false;
            }

            if (ShouldUsePortalBeforeFastGoToZone(isHideout, isTown, _crossZoneFastGoAttemptsInArea) &&
                (!_portalThrottleSw.IsRunning || _portalThrottleSw.ElapsedMilliseconds >= 3500))
            {
                // Full network-bubble radius (260f): covers Ziggurat Refuge and Labyrinth Hideout spawn -> Map Device portals!
                // Prefer portals explicitly owned by the leader ('Portal to <Map> - <LeaderName>').
                var portal = LokiPoe.ObjectManager.GetObjectsByType<Portal>()
                    .Where(p => p != null && p.IsValid && p.IsTargetable && p.Distance <= 260f)
                    .OrderByDescending(p => !string.IsNullOrEmpty(p.Name) &&
                                            p.Name.IndexOf(leaderName, StringComparison.OrdinalIgnoreCase) >= 0)
                    .ThenBy(p => p.Distance)
                    .FirstOrDefault();

                if (portal != null)
                {
                    string candidatePortalKey = NormalizeHideoutPortalKey(portal.Name);
                    if (isHideout && ShouldSuppressHideoutPortalReentry(
                            candidatePortalKey,
                            _hideoutPortalBounceKey,
                            _hideoutPortalBounceCount,
                            _hideoutPortalBounceSw.ElapsedMilliseconds))
                    {
                        if (!_zoneSyncThrottleSw.IsRunning || _zoneSyncThrottleSw.ElapsedMilliseconds >= 10000)
                        {
                            _zoneSyncThrottleSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] Holding in Hideout — skipping re-entry into '{0}' (bounce #{1}, elapsed={2:F0}s) while leader '{3}' is in an unreachable sub-zone/temple.",
                                candidatePortalKey, _hideoutPortalBounceCount, _hideoutPortalBounceSw.Elapsed.TotalSeconds, leaderName);
                        }
                        return false;
                    }

                    if (portal.Distance > 12f && PlayerMoverManager.Current != null)
                    {
                        PlayerMoverManager.Current.MoveTowards(portal.Position);
                        if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 3000)
                        {
                            _moveLogThrottleSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] Leader '{0}' in another zone — moving to portal '{1}' (dist={2:F1}).",
                                leaderName, portal.Name, portal.Distance);
                        }
                        await Coroutine.Sleep(150);
                        return true;
                    }
                    // Stop movement FIRST so we don't overshoot the portal during the staggered click jitter.
                    await Coroutines.FinishCurrentAction(true);
                    if (!portal.IsValid || !portal.IsTargetable || portal.Distance > 16f)
                    {
                        if (portal.IsValid && portal.Distance > 16f && PlayerMoverManager.Current != null)
                        {
                            PlayerMoverManager.Current.MoveTowards(portal.Position);
                            Log.InfoFormat("[PartyFollowTask] Portal '{0}' still {1:F1}f away — moving closer before InteractWith.",
                                portal.Name, portal.Distance);
                        }
                        return true;
                    }
                    // Staggered portal-entry jitter (150-450 ms) so multiple followers don't click simultaneously
                    await Coroutine.Sleep(_jitterRng.Next(150, 450));
                    if (!portal.IsValid || !portal.IsTargetable || portal.Distance > 16f)
                        return true;
                    _portalThrottleSw.Restart();
                    if (isHideout)
                    {
                        _hideoutPortalPendingKey = candidatePortalKey;
                        _hideoutPortalEnteredTargetMap = false;
                        _sawLeaderSinceHideoutPortalEntry = false;
                    }
                    uint prePortalHash = LokiPoe.LocalData.AreaHash;
                    Log.InfoFormat("[PartyFollowTask] Entering portal '{0}' (dist={1:F1}, targetable={2}) to join leader '{3}'.",
                        portal.Name, portal.Distance, portal.IsTargetable, leaderName);
                    bool interactOk = await Coroutines.InteractWith(portal, false);
                    for (int w = 0; w < 6; w++)
                    {
                        await Coroutine.Sleep(250);
                        if (!LokiPoe.IsInGame || LokiPoe.LocalData.AreaHash != prePortalHash)
                            break;
                        if (LokiPoe.InGameState.GlobalWarningDialog.IsOpened)
                        {
                            Log.Info("[PartyFollowTask] Confirming GlobalWarningDialog on portal entry.");
                            LokiPoe.InGameState.GlobalWarningDialog.ConfirmDialog();
                        }
                        else if (LokiPoe.InGameState.GlobalWarningDialog.IsAtlasResetWarningOpen)
                        {
                            Log.InfoFormat("[PartyFollowTask] Confirming AtlasResetWarning ('{0}') on portal entry.",
                                LokiPoe.InGameState.GlobalWarningDialog.BodyText);
                            LokiPoe.InGameState.GlobalWarningDialog.ConfirmDialog();
                        }
                    }
                    if (LokiPoe.IsInGame && LokiPoe.LocalData.AreaHash == prePortalHash)
                    {
                        if (isHideout)
                        {
                            if (string.Equals(_hideoutPortalFailKey, candidatePortalKey, StringComparison.OrdinalIgnoreCase))
                                _hideoutPortalFailCount++;
                            else
                            {
                                _hideoutPortalFailKey = candidatePortalKey;
                                _hideoutPortalFailCount = 1;
                            }
                            if (_hideoutPortalFailCount >= 3)
                            {
                                _hideoutPortalBounceKey = candidatePortalKey;
                                _hideoutPortalBounceCount = _hideoutPortalFailCount;
                                _hideoutPortalBounceSw.Restart();
                                string blockedMsg = $"Portal '{portal.Name}' rejected {_hideoutPortalFailCount}x (likely missing quest state).";
                                var st = MarketBridgeService.GetLocalTeamState();
                                st.BlockedReason = blockedMsg;
                                st.LastError = blockedMsg;
                                st.UpdatedUtc = DateTime.UtcNow;
                                MarketBridgeService.UpdateLocalTeamState(st);
                                Log.WarnFormat("[PartyFollowTask] {0} Holding in Hideout and reporting to peer via TeamPeerState.", blockedMsg);
                            }
                        }
                        Log.WarnFormat("[PartyFollowTask] Portal '{0}' InteractWith returned {1} but AreaHash unchanged ({2}); fail #{3}/3.",
                            portal.Name, interactOk, prePortalHash, _hideoutPortalFailCount);
                    }
                    else if (isHideout)
                    {
                        _hideoutPortalFailKey = string.Empty;
                        _hideoutPortalFailCount = 0;
                        var st = MarketBridgeService.GetLocalTeamState();
                        if (!string.IsNullOrEmpty(st.BlockedReason))
                        {
                            st.BlockedReason = string.Empty;
                            st.UpdatedUtc = DateTime.UtcNow;
                            MarketBridgeService.UpdateLocalTeamState(st);
                        }
                    }
                    return true;
                }

                // If no map portal is loaded yet in a FOREIGN Hideout (e.g. spawn/waypoint in Leader's Labyrinth Hideout
                // is just outside the Map Device's entity bubble), walk toward the Map Device/hub anchor (only while > 45f away)
                // so portals stream in. Never block FastGoToZone when inside our OWN Hideout or already beside the Map Device!
                bool inOwnHideout = LokiPoe.CurrentWorldArea?.IsMyHideoutArea == true &&
                                    !LokiPoe.InGameState.IsLeaveHideoutButtonShowing;
                if (isHideout && !inOwnHideout && PlayerMoverManager.Current != null)
                {
                    var hubAnchor = LokiPoe.ObjectManager.Objects
                        .Where(o => o != null && o.IsValid && o.Distance > 45f && o.Distance <= 400f &&
                                    (((o.Metadata ?? string.Empty).Contains("MapDevice", StringComparison.OrdinalIgnoreCase)) ||
                                     ((o.Name ?? string.Empty).Contains("Map Device", StringComparison.OrdinalIgnoreCase))))
                        .OrderBy(o => o.Distance)
                        .FirstOrDefault();
                    var anchorPos = hubAnchor != null
                        ? hubAnchor.Position
                        : LokiPoe.InstanceInfo.MinimapIcons
                            .Where(i => i != null && i.MinimapIcon != null && i.LastSeenPosition != DreamPoeBot.Common.Vector2i.Zero &&
                                        (((i.MinimapIcon.Name ?? string.Empty).Contains("MapDevice", StringComparison.OrdinalIgnoreCase)) ||
                                         ((i.MinimapIcon.Name ?? string.Empty).Contains("Portal", StringComparison.OrdinalIgnoreCase)) ||
                                         ((i.MinimapIcon.Name ?? string.Empty).Contains("Stash", StringComparison.OrdinalIgnoreCase))) &&
                                        i.LastSeenPosition.Distance(LokiPoe.Me.Position) > 45f)
                            .OrderByDescending(i => (i.MinimapIcon.Name ?? string.Empty).Contains("MapDevice", StringComparison.OrdinalIgnoreCase) ||
                                                    (i.MinimapIcon.Name ?? string.Empty).Contains("Portal", StringComparison.OrdinalIgnoreCase))
                            .ThenBy(i => i.LastSeenPosition.Distance(LokiPoe.Me.Position))
                            .Select(i => i.LastSeenPosition)
                            .FirstOrDefault();
                    if (anchorPos != DreamPoeBot.Common.Vector2i.Zero)
                    {
                        PlayerMoverManager.Current.MoveTowards(anchorPos);
                        if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 4000)
                        {
                            _moveLogThrottleSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] No portal in Hideout bubble yet — walking toward Map Device/hub anchor @ {0} (dist={1:F1}) to stream in '{2}' portals.",
                                anchorPos, anchorPos.Distance(LokiPoe.Me.Position), leaderName);
                        }
                        await Coroutine.Sleep(150);
                        return true;
                    }
                }
            }

            // Skip PartyHud.FastGoToZone from inside an Endgame Map for the first 25s so sub-zone portals (e.g. Abyssal Depths)
            // don't cause an instant Hideout bounce loop. If the leader is still in another zone after 25s (e.g. finished the map
            // and opened a new map while follower was stranded), allow FastGoToZone with backoff to rejoin!
            if (LokiPoe.CurrentWorldArea != null &&
                !LokiPoe.CurrentWorldArea.IsTown &&
                !LokiPoe.CurrentWorldArea.IsHideoutArea &&
                LokiPoe.CurrentWorldArea.IsMap)
            {
                if (!_leaderAwayInMapSw.IsRunning)
                    _leaderAwayInMapSw.Restart();

                if (_leaderAwayInMapSw.ElapsedMilliseconds < 25000)
                {
                    if (!_zoneSyncThrottleSw.IsRunning || _zoneSyncThrottleSw.ElapsedMilliseconds >= 10000)
                    {
                        _zoneSyncThrottleSw.Restart();
                        Log.InfoFormat("[PartyFollowTask] In Endgame Map '{0}' — skipping FastGoToZone('{1}') to prevent Hideout bounce loop ({2:F0}s/25s grace for sub-zone portal or leader return).",
                            LokiPoe.CurrentWorldArea.Name, leaderName, _leaderAwayInMapSw.ElapsedMilliseconds / 1000.0);
                    }
                    return false;
                }

                // Grace period expired — leader left this map for Hideout or another map; proceed to FastGoToZone with backoff below.
                Log.InfoFormat("[PartyFollowTask] Leader '{0}' away from Endgame Map '{1}' for {2:F0}s — attempting FastGoToZone to rejoin.",
                    leaderName, LokiPoe.CurrentWorldArea.Name, _leaderAwayInMapSw.ElapsedMilliseconds / 1000.0);
            }
            else
            {
                _leaderAwayInMapSw.Reset();
            }

            if (_zoneSyncThrottleSw.IsRunning && _zoneSyncThrottleSw.ElapsedMilliseconds < fastGoCooldownMs)
                return false;

            _zoneSyncThrottleSw.Restart();
            _crossZoneFastGoAttemptsInArea++;
            try
            {
                var res = LokiPoe.InGameState.PartyHud.FastGoToZone(leaderName);
                Log.InfoFormat("[PartyFollowTask] Leader '{0}' in another zone — FastGoToZone returned {1} (attempt {2}, next retry {3}s).",
                    leaderName, res, _crossZoneFastGoAttemptsInArea, fastGoCooldownMs / 1000);
                await Coroutine.Sleep(1200);
                return true;
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[PartyFollowTask] FastGoToZone('{0}') warning: {1}", leaderName, ex.Message);
                return false;
            }
        }

        private static async Task<bool> TryDisembarkAct4ShipAsync(string leaderName, Player leaderObj)
        {
            var area = LokiPoe.CurrentWorldArea;
            if (area == null || area.IsTown || area.IsHideoutArea)
                return false;

            string areaId = area.Id ?? string.Empty;
            string areaName = area.Name ?? string.Empty;
            if (!areaId.StartsWith("G4_", StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                var myPos = LokiPoe.MyPosition;
                if (leaderObj != null && DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(myPos, leaderObj.Position))
                    return false;

                double lastPosAge = _lastSubFloorTransPosSw.IsRunning ? _lastSubFloorTransPosSw.Elapsed.TotalSeconds : double.MaxValue;
                var disembarkDoor = LokiPoe.ObjectManager.GetObjectsByType<AreaTransition>()
                    .Where(t => t != null && t.IsValid && t.IsTargetable && t.Distance <= 160f &&
                                IsAct4BoatDisembarkTransition(areaId, areaName, t.Name, t.Metadata) &&
                                !IsRecentlyUsedTransition(t.Position, _lastSubFloorTransPos, lastPosAge, cooldownSeconds: 8.0))
                    .OrderBy(t => t.Distance)
                    .FirstOrDefault();

                if (disembarkDoor != null)
                {
                    if (disembarkDoor.Distance > 20f && PlayerMoverManager.Current != null)
                    {
                        var approach = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(disembarkDoor.Position)
                            ? disembarkDoor.Position
                            : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(disembarkDoor.Position, 25, true);
                        if (approach == DreamPoeBot.Common.Vector2i.Zero)
                            approach = disembarkDoor.Position;
                        if (PlayerMoverManager.Current.MoveTowards(approach))
                        {
                            await Coroutine.Sleep(120);
                            return true;
                        }
                    }

                    var beforePos = LokiPoe.MyPosition;
                    uint beforeHash = LokiPoe.LocalData.AreaHash;
                    _lastSubFloorTransPos = disembarkDoor.Position;
                    _lastSubFloorTransPosSw.Restart();
                    Log.InfoFormat("[PartyFollowTask] Disembarking Act 4 arrival ship via '{0}' @ {1} to follow '{2}'.",
                        disembarkDoor.Name, disembarkDoor.Position, leaderName);
                    await Coroutines.FinishCurrentAction();
                    await Coroutines.InteractWith(disembarkDoor, false);
                    for (int step = 0; step < 20; step++)
                    {
                        await Coroutine.Sleep(100);
                        if (!LokiPoe.IsInGame)
                            break;
                        if (LokiPoe.LocalData.AreaHash != beforeHash || LokiPoe.MyPosition.Distance(beforePos) > 45f)
                            break;
                    }
                    try { DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.Reload(true); } catch { }
                    return true;
                }

                var shipAnchor = LokiPoe.ObjectManager.Objects
                    .Where(o => o != null && o.IsValid && o.Distance <= 220f &&
                                !((o.Metadata ?? string.Empty).Contains("PrisonDock", StringComparison.OrdinalIgnoreCase)) &&
                                ((o.Metadata ?? string.Empty).Contains("ShipGangplankDown", StringComparison.OrdinalIgnoreCase) ||
                                 (o.Metadata ?? string.Empty).Contains("SubsceneShip", StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(o => (o.Metadata ?? string.Empty).Contains("ShipGangplankDown", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(o => o.Distance)
                    .FirstOrDefault();

                if (shipAnchor != null && PlayerMoverManager.Current != null)
                {
                    var gangplankWalk = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(shipAnchor.Position, 35, true);
                    if (gangplankWalk != DreamPoeBot.Common.Vector2i.Zero &&
                        myPos.Distance(gangplankWalk) > 15f &&
                        DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(myPos, gangplankWalk) &&
                        PlayerMoverManager.Current.MoveTowards(gangplankWalk))
                    {
                        await Coroutine.Sleep(120);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[PartyFollowTask] TryDisembarkAct4ShipAsync warning: {0}", ex.Message);
            }

            return false;
        }

        private static async Task<bool> TryRecoverViaTrialLiftAsync(string leaderName, float distToLeader)
        {
            if (PlayerMoverManager.Current == null)
                return false;

            try
            {
                var myPos = LokiPoe.MyPosition;

                // 1. If a targetable wall/lever LiftButton (excluding platform trigger) is reachable on our side, click it to summon the lift.
                var liftButton = LokiPoe.ObjectManager.Objects
                    .Where(o => o != null && o.IsValid && o.IsTargetable && o.Distance <= 160f &&
                                (o.Metadata ?? string.Empty).Contains("LiftButton", StringComparison.OrdinalIgnoreCase) &&
                                !(o.Metadata ?? string.Empty).Contains("Platform", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(o => o.Distance)
                    .FirstOrDefault();

                if (liftButton != null)
                {
                    var btnWalk = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(liftButton.Position)
                        ? liftButton.Position
                        : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(liftButton.Position, 15, true);
                    if (btnWalk != DreamPoeBot.Common.Vector2i.Zero &&
                        DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(myPos, btnWalk))
                    {
                        if (liftButton.Distance > 24f)
                        {
                            PlayerMoverManager.Current.MoveTowards(btnWalk);
                            await Coroutine.Sleep(120);
                            return true;
                        }
                        if (!_liftInteractSw.IsRunning || _liftInteractSw.ElapsedMilliseconds >= 900)
                        {
                            _liftInteractSw.Restart();
                            Log.InfoFormat("[PartyFollowTask] Separated from '{0}' (dist={1:F1}) by Trial lift — clicking LiftButton @ {2}.",
                                leaderName, distToLeader, liftButton.Position);
                            await Coroutines.FinishCurrentAction();
                            await Coroutines.InteractWith(liftButton, false);
                            await Coroutine.Sleep(450);
                        }
                        return true;
                    }
                }

                // 2. Otherwise step onto any reachable LiftPlatformLarge / LiftButton_Platform center so the elevator carries us across.
                var platform = LokiPoe.ObjectManager.Objects
                    .Where(o => o != null && o.IsValid && o.Distance <= 140f &&
                                ((o.Metadata ?? string.Empty).Contains("LiftPlatform", StringComparison.OrdinalIgnoreCase) ||
                                 (o.Metadata ?? string.Empty).Contains("LiftButton_Platform", StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(o => o.Distance)
                    .FirstOrDefault();

                if (platform != null)
                {
                    var liftWalk = DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.IsWalkable(platform.Position)
                        ? platform.Position
                        : DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.FastWalkablePositionFor(platform.Position, 15, true);
                    if (liftWalk != DreamPoeBot.Common.Vector2i.Zero &&
                        liftWalk.Distance(platform.Position) <= 20f &&
                        DreamPoeBot.Loki.Bot.Pathfinding.ExilePather.PathExistsBetween(myPos, liftWalk))
                    {
                        if (myPos.Distance(liftWalk) > 8f)
                        {
                            PlayerMoverManager.Current.MoveTowards(liftWalk);
                            await Coroutine.Sleep(120);
                        }
                        else
                        {
                            await Coroutine.Sleep(250);
                        }
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[PartyFollowTask] TryRecoverViaTrialLiftAsync warning: {0}", ex.Message);
            }

            return false;
        }

        private static AreaTransition FindBestSubFloorTransition()
        {
            try
            {
                double lastPosAge = _lastSubFloorTransPosSw.IsRunning ? _lastSubFloorTransPosSw.Elapsed.TotalSeconds : double.MaxValue;
                var candidates = LokiPoe.ObjectManager.GetObjectsByType<AreaTransition>()
                    .Where(t => t != null && t.IsValid && t.IsTargetable && t.Distance <= 120f)
                    .Where(t => !IsRecentlyUsedTransition(t.Position, _lastSubFloorTransPos, lastPosAge))
                    .OrderByDescending(t => IsPreferredSubFloorTransitionName(t.Name))
                    .ThenBy(t => t.Distance)
                    .ToList();
                return candidates.FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private static async Task<bool> NavigateToSubFloorTransitionAsync(
            AreaTransition subFloorTrans,
            string leaderName,
            float distToLeader)
        {
            if (subFloorTrans.Distance > 20f && PlayerMoverManager.Current != null)
            {
                PlayerMoverManager.Current.MoveTowards(subFloorTrans.Position);
                if (!_moveLogThrottleSw.IsRunning || _moveLogThrottleSw.ElapsedMilliseconds >= 3000)
                {
                    _moveLogThrottleSw.Restart();
                    Log.InfoFormat("[PartyFollowTask] Same-zone path to '{0}' stalled (dist={1:F1}) — moving to nearby transition '{2}' (dist={3:F1}).",
                        leaderName, distToLeader, subFloorTrans.Name, subFloorTrans.Distance);
                }
                await Coroutine.Sleep(150);
                return true;
            }

            _subFloorTransitionSw.Restart();
            _lastSubFloorTransPos = subFloorTrans.Position;
            _lastSubFloorTransPosSw.Restart();
            _farLeaderStallSw.Reset();
            _farLeaderBestDist = float.MaxValue;
            Log.InfoFormat("[PartyFollowTask] Same-zone path to '{0}' stalled (dist={1:F1}) — interacting with transition '{2}' to follow across sub-floor.",
                leaderName, distToLeader, subFloorTrans.Name);
            await Coroutines.InteractWith(subFloorTrans, false);
            await Coroutine.Sleep(900);
            return true;
        }

        private static Player FindLeaderObject(string leaderName)
        {
            try
            {
                return LokiPoe.ObjectManager.GetObjectsByType<Player>()
                    .FirstOrDefault(p => p != null && p.IsValid &&
                                         string.Equals(p.Name?.Trim(), leaderName, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return null;
            }
        }
    }
}
