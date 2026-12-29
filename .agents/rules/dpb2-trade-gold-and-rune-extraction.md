---
trigger: model_decision
description: Live-proven DPB2 0.4.6.24 Trade2 Instant Buyout (ViewItemsInInventory), Faustus Currency Exchange Gold-fee guard (Divine Orb vs bulk Exalted Orb), 4-Socket Rune Extraction (corrupted bases, Atziri's Splendour exclusion, LocalId mutation, GlobalWarningDialog), full-backpack collect->stash safety, Ctrl+RightClick bulk transfer, and Supervisor 3-way DLL sync.
---

# DPB2 Trade, Gold-Fee & 4-Socket Rune Extraction Contracts

1. **`ViewItemsInInventory` Callback Contract (`NoTooltip` Trap)**:
   - Parameter 2 of `InventoryControlWrapper.ViewItemsInInventory(shouldViewItem, isOpened)` is **`isOpened`** (stops when `false`), **never** `workDone`.
   - Always pass `() => LokiPoe.InGameState.NPCBuyWindowUi.IsOpened` (or `TradeUi.IsOpened`), with a single retry if `GetItemCost` returns `NoTooltip`.

2. **PoE2 Currency Exchange Gold-Fee Rule (`Divine Orb` vs Bulk `Exalted Orb`)**:
   - PoE2 charges Gold **per item received** on Currency Exchange (e.g., receiving `2,740 Exalted Orb` costs **`328,800 Gold`**).
   - **Never** place a headless `MarketApi` order receiving `> 500 Exalted Orb` for high-value items (`Perfect * Rune`, `Orb of Extraction`, `Masterwork Rune`, etc.). Always quote against **`Divine Orb`** (drops fee by ~99.7%).

3. **4-Socket Rune Extraction Contracts (`Poe2RuneExtractionService`)**:
   - **Corrupted 4-socket bases work** (corruption only blocks *adding new sockets*). Never filter out `corrupted: true` for 4+ socket Extraction searches.
   - **Exclude locked uniques** (`Atziri's Splendour` / `Sacrificial Regalia` carries `"Only Soul Cores can be socketed"`). Emit `"type_filters": { "filters": { "rarity": { "option": "nonunique" } } }` for `rune_sockets >= 4`.
   - **Memory reading & `LocalId` mutation**: `Item.SocketedGems` directly exposes socketed Runes (`Class="SoulCore"`, `FullName`, index `0..3`), so Socket-Bound rune checks (`Aldur's Legacy`) work natively. **Every socket action mutates `Item.LocalId`** (`7 -> 9`) — always re-locate the item by `(x, y)` cell after each click.
   - **`Masterwork Rune` Confirmation Popup**: Applying `Masterwork Rune` opens **`LokiPoe.InGameState.GlobalWarningDialog`** (`BodyText = "Upgrade {Greater Iron Rune} to {Perfect Iron Rune}?"`, `ActionText = "accept"`).

4. **Faustus Full-Backpack Collect & Bulk Transfer**:
   - When collecting large currency fills (e.g., `3,450 Exalted Orb` > 60-cell backpack capacity), compare remaining `BuyingQuantity`/`SellingQuantity` after `Retrieve*Currency(true)`. If unchanged, close `CurrencyExchangeUi` and stash first — never loop.
   - On PC, **`Ctrl+RightClick`** moves every stack of that currency type between backpack, Stash, Trade, or Currency Exchange in 1 click.

5. **Zero-Cloudflare Live Economy Data**:
   - `eoddb.com` blocks raw `HttpClient` requests with Cloudflare `403`. Use **`https://poe.ninja/poe2/api/economy/exchange/current/overview?league=<league>&type=<cat>`** (`Currency`, `Runes`, `Delirium`, `Breach`, `SoulCores`) for live unblocked rates. Restrict `SoulCores` 3-to-1 EV to the 16 standard reforgeable `soul-core-of-*` cores.

6. **Supervisor Per-Slot Sync Verification**:
   - `Dpb2Supervisor` runs from `slots\main\dpb\` and `slots\mule\dpb\`, NOT `DPB2_Live\`. Always sync `ForbiddenRitesBot.dll` + modified `.cs` files to **all 3 locations** (`DPB2_Live`, `slots\main\dpb`, `slots\mule\dpb`) and verify identical SHA-256 hashes.
