using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.Objects;
using log4net;

namespace DPB2BotSuite.Bot
{
    /// <summary>
    /// Out-of-game Team Supply &amp; Quest Reporter using MarketBridgeService (TeamPeerState)
    /// and direct in-game Hideout TradeUi handoffs.
    /// </summary>
    public sealed class TeamSupplyTask : ITask
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static readonly object RequestLock = new object();
        private static readonly List<TeamResourceRequest> LocalRequests = new List<TeamResourceRequest>();

        private readonly Stopwatch _pollSw = new Stopwatch();
        private readonly Stopwatch _tradeCooldownSw = new Stopwatch();
        private readonly Stopwatch _tradeWaitSw = new Stopwatch();
        private string _activeRequestId = string.Empty;
        private int _tradeState; // 0=Idle, 1=InitiatingTrade, 2=OfferingItem, 3=WaitingAccept

        public string Name => "TeamSupplyTask";
        public string Description => "Shares ActiveEndgameQuests/NeededResources via TeamPeerState and performs direct Hideout TradeUi supply handoffs.";
        public string Author => "Antigravity";
        public string Version => "1.0.0";

        public static void EnqueueRequest(string category, string itemName, int minTier = 0, int maxTier = 16, int quantity = 1, string reason = "")
        {
            lock (RequestLock)
            {
                bool exists = LocalRequests.Any(r =>
                    string.Equals(r.Status, "Pending", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.Category, category ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.ItemName, itemName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                    r.MinTier == minTier &&
                    r.MaxTier == maxTier);
                if (exists) return;

                LocalRequests.Add(new TeamResourceRequest
                {
                    RequestId = Guid.NewGuid().ToString("N").Substring(0, 8),
                    Category = category ?? string.Empty,
                    ItemName = itemName ?? string.Empty,
                    MinTier = minTier,
                    MaxTier = maxTier,
                    Quantity = Math.Max(1, quantity),
                    Reason = reason ?? string.Empty,
                    Status = "Pending",
                    CreatedUtc = DateTime.UtcNow
                });
            }
        }

        public static void ClearFulfilledRequests()
        {
            lock (RequestLock)
            {
                LocalRequests.RemoveAll(r => !string.Equals(r.Status, "Pending", StringComparison.OrdinalIgnoreCase));
            }
        }

        public void Start()
        {
            _pollSw.Reset();
            _tradeCooldownSw.Reset();
            _tradeWaitSw.Reset();
            _activeRequestId = string.Empty;
            _tradeState = 0;
        }

        public void Tick() { }
        public void Stop() { _tradeState = 0; _activeRequestId = string.Empty; }

        public MessageResult Message(Message message) => MessageResult.Unprocessed;

        public Task<LogicResult> Logic(Logic logic) => Task.FromResult(LogicResult.Unprovided);

        public async Task<bool> Run()
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            var area = LokiPoe.CurrentWorldArea;
            if (area == null || !area.IsHideoutArea)
                return false;

            if (TradeSellerTask.HasActiveTrade)
                return false;

            // Publish local quests + pending resource requests every 5s via TeamPeerState
            if (!_pollSw.IsRunning || _pollSw.ElapsedMilliseconds >= 5000)
            {
                _pollSw.Restart();
                PublishLocalState();

                int myPort = DPB2CoreSettings.Instance.MarketBridgePort;
                int peerPort = myPort == 17889 ? 17892 : 17889;
                MarketBridgeService.EnsureTeamPumpRunning();
                MarketBridgeService.QueueOutboundPeerStatePoll($"http://127.0.0.1:{peerPort}/api/team/state", null);
            }

            // Requester side: accept an incoming Hideout TradeUi if we have a pending request matching OtherOffer
            if (LokiPoe.InGameState.TradeUi.IsOpened && _tradeState == 0)
            {
                return await HandleIncomingSupplyTradeAsync();
            }

            // Supplier side: fulfill a peer's pending NeededResources item via Hideout TradeUi
            var peer = MarketBridgeService.GetCachedPolledPeerState();
            if (peer == null || !peer.IsInGame || !peer.IsInTownOrHideout || string.IsNullOrWhiteSpace(peer.CharacterName))
            {
                if (_tradeState != 0) ResetTradeState();
                return false;
            }

            var pending = peer.NeededResources?.FirstOrDefault(r =>
                r != null && string.Equals(r.Status, "Pending", StringComparison.OrdinalIgnoreCase));
            if (pending == null)
            {
                if (_tradeState != 0) ResetTradeState();
                return false;
            }

            if (_tradeState == 0 && _tradeCooldownSw.IsRunning && _tradeCooldownSw.ElapsedMilliseconds < 15000)
                return false;

            var matchItem = FindMatchingInventoryItem(pending);
            if (matchItem == null)
                return false;

            // Ensure peer is physically present in this Hideout before sending /tradewith
            bool peerNearby = LokiPoe.ObjectManager.GetObjectsByType<Player>()
                .Any(p => p != null && p.IsValid && string.Equals(p.Name, peer.CharacterName, StringComparison.OrdinalIgnoreCase));
            if (!peerNearby)
                return false;

            return await HandleOutgoingSupplyTradeAsync(peer, pending, matchItem);
        }

        private void PublishLocalState()
        {
            var st = MarketBridgeService.GetLocalTeamState();
            st.CharacterName = LokiPoe.Me.Name ?? string.Empty;
            st.Level = LokiPoe.Me.Level;
            st.AreaId = LokiPoe.CurrentWorldArea?.Id ?? string.Empty;
            st.AreaName = LokiPoe.CurrentWorldArea?.Name ?? string.Empty;
            st.AreaHash = LokiPoe.LocalData.AreaHash;
            st.IsInGame = true;
            st.IsInTownOrHideout = true;
            st.IsDead = false;
            st.BotRunning = true;
            st.PosX = LokiPoe.Me.Position.X;
            st.PosY = LokiPoe.Me.Position.Y;
            st.ActiveEndgameQuests = ReadActiveEndgameQuests();
            lock (RequestLock)
            {
                st.NeededResources = LocalRequests.Select(r => new TeamResourceRequest
                {
                    RequestId = r.RequestId,
                    Category = r.Category,
                    ItemName = r.ItemName,
                    MinTier = r.MinTier,
                    MaxTier = r.MaxTier,
                    Quantity = r.Quantity,
                    Reason = r.Reason,
                    Status = r.Status,
                    CreatedUtc = r.CreatedUtc
                }).ToList();
            }
            st.UpdatedUtc = DateTime.UtcNow;
            MarketBridgeService.UpdateLocalTeamState(st);
        }

        private static List<string> ReadActiveEndgameQuests()
        {
            try
            {
                var states = LokiPoe.InGameState.GetCurrentQuestStates();
                if (states == null) return new List<string>();
                return states
                    .Where(kv => !string.IsNullOrEmpty(kv.Key) &&
                                 (kv.Key.StartsWith("Endgame", StringComparison.OrdinalIgnoreCase) ||
                                  kv.Key.StartsWith("Incursion", StringComparison.OrdinalIgnoreCase)))
                    .Select(kv => $"{kv.Key}: {(kv.Value.Value?.QuestStateText ?? "Active").Trim()}")
                    .Take(16)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        private async Task<bool> HandleIncomingSupplyTradeAsync()
        {
            List<TeamResourceRequest> pending;
            lock (RequestLock)
            {
                pending = LocalRequests
                    .Where(r => string.Equals(r.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            if (pending.Count == 0)
                return false;

            var tradeCtrl = LokiPoe.InGameState.TradeUi.TradeControl;
            var otherOffer = tradeCtrl?.InventoryControl_OtherOffer?.Inventory?.Items;
            if (otherOffer == null || otherOffer.Count == 0)
                return true;

            var matchedReq = pending.FirstOrDefault(r => otherOffer.Any(it => ItemMatchesRequest(it, r)));
            if (matchedReq == null)
                return false;

            tradeCtrl.Accept(true);
            await Coroutine.Sleep(500);
            if (!LokiPoe.InGameState.TradeUi.IsOpened)
            {
                lock (RequestLock)
                {
                    var req = LocalRequests.FirstOrDefault(r => r.RequestId == matchedReq.RequestId);
                    if (req != null) req.Status = "Fulfilled";
                }
                Log.InfoFormat("[TeamSupplyTask] Accepted supply trade and fulfilled request '{0}' ({1} {2}).",
                    matchedReq.RequestId, matchedReq.Category, matchedReq.ItemName);
            }
            return true;
        }

        private async Task<bool> HandleOutgoingSupplyTradeAsync(TeamPeerState peer, TeamResourceRequest req, Item item)
        {
            if (_tradeState == 0)
            {
                _activeRequestId = req.RequestId;
                _tradeState = 1;
                _tradeWaitSw.Restart();
                Log.InfoFormat("[TeamSupplyTask] Initiating Hideout /tradewith {0} to deliver '{1}' (ReqId={2})...",
                    peer.CharacterName, item.FullName ?? item.Name, req.RequestId);
                await WhisperTradeListener.SendChatCommandAsync($"/tradewith {peer.CharacterName}");
                await Coroutine.Sleep(600);
                return true;
            }

            if (_tradeWaitSw.ElapsedMilliseconds > 25000)
            {
                Log.WarnFormat("[TeamSupplyTask] Supply trade timed out for '{0}' (ReqId={1}); cooling down 15s.",
                    peer.CharacterName, _activeRequestId);
                ResetTradeState();
                return true;
            }

            if (!LokiPoe.InGameState.TradeUi.IsOpened)
            {
                await Coroutine.Sleep(300);
                return true;
            }

            var tradeCtrl = LokiPoe.InGameState.TradeUi.TradeControl;
            if (tradeCtrl == null)
            {
                ResetTradeState();
                return true;
            }

            if (_tradeState == 1)
            {
                var mainInv = LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main);
                var invItem = mainInv?.Items?.FirstOrDefault(i => i != null && i.LocalId == item.LocalId);
                if (invItem == null)
                {
                    ResetTradeState();
                    return true;
                }
                LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.FastMove(invItem.LocalId);
                await Coroutine.Sleep(450);
                _tradeState = 2;
                return true;
            }

            if (_tradeState == 2)
            {
                tradeCtrl.Accept(true);
                await Coroutine.Sleep(600);
                _tradeState = 3;
                return true;
            }

            if (!LokiPoe.InGameState.TradeUi.IsOpened)
            {
                Log.InfoFormat("[TeamSupplyTask] Supply trade completed for '{0}' (ReqId={1}).",
                    peer.CharacterName, _activeRequestId);
                ResetTradeState();
            }
            return true;
        }

        private void ResetTradeState()
        {
            _tradeState = 0;
            _activeRequestId = string.Empty;
            _tradeCooldownSw.Restart();
        }

        private static Item FindMatchingInventoryItem(TeamResourceRequest req)
        {
            var inv = LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main);
            if (inv?.Items == null) return null;
            return inv.Items.FirstOrDefault(i => i != null && ItemMatchesRequest(i, req));
        }

        internal static bool ItemMatchesRequest(Item item, TeamResourceRequest req)
        {
            if (item == null || req == null) return false;
            string name = item.FullName ?? item.Name ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(req.ItemName) &&
                name.IndexOf(req.ItemName, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (string.Equals(req.Category, "Waystone", StringComparison.OrdinalIgnoreCase))
            {
                bool isMap = string.Equals(item.Class, "Map", StringComparison.OrdinalIgnoreCase) ||
                             name.IndexOf("Waystone", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isMap) return false;
                int tier = item.MapTier;
                return tier >= req.MinTier && (req.MaxTier <= 0 || tier <= req.MaxTier);
            }

            if (!string.IsNullOrWhiteSpace(req.Category) &&
                string.Equals(item.Class, req.Category, StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }
    }
}
