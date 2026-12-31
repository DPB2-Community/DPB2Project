<#
.SYNOPSIS
    Interactive & scriptable PoE2 Build Creator and Recommender for DPB2Project.
.DESCRIPTION
    Supports 5 build-creation workflows:
      1. Recommend  - 4-question Q&A matching from BuildProfiles/*.json + routine readiness
      2. PobCode    - Raw Path of Building 2 Base64+zlib share code
      3. Xml        - Local Path of Building 2 XML export
      4. Pobbin     - https://pobb.in/<id> URL (auto-fetches /raw PoB2 code)
      5. Mobalytics - https://mobalytics.gg/poe-2/builds/... (parses __PRELOADED_STATE__)
      6. PoeNinja   - https://poe.ninja/poe2/builds... (class/ascendancy/skill template)

    Outputs a full Build Bundle:
      - BuildProfiles/<ProfileName>.json
      - docs/builds/<ProfileName>.md (human-readable leveling/gem/gear/trade guide)
      - Recommended IRoutine, ItemFilter, and Dpb2CliArguments snippet
#>
[CmdletBinding()]
param(
    [ValidateSet("Auto", "Recommend", "PobCode", "Xml", "Pobbin", "Mobalytics", "PoeNinja")]
    [string]$Mode = "Auto",

    [string]$Source = "",
    [string]$ProfileName = "",

    # Guided Q&A parameters (used in Recommend mode or -NonInteractive)
    [ValidateSet("Any", "Caster", "Minion", "Melee", "BowCrossbow")]
    [string]$Playstyle = "Any",

    [ValidateSet("Any", "LeagueStart", "Bossing", "Mapping", "Party")]
    [string]$Goal = "Any",

    [ValidateSet("Any", "Starter", "Mid", "High")]
    [string]$Budget = "Any",

    [switch]$ProvenOnly,
    [switch]$NonInteractive,

    [string]$OutProfileDir = "",
    [string]$OutGuideDir = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutProfileDir)) { $OutProfileDir = Join-Path $RepoRoot "BuildProfiles" }
if ([string]::IsNullOrWhiteSpace($OutGuideDir)) { $OutGuideDir = Join-Path $RepoRoot "docs\builds" }

$BuildCatalog = @(
    @{ File = "Witch_ED_Contagion_Lich_1_0.json"; Name = "Witch ED/Contagion Lich (PoE2 1.0)"; Playstyle = "Caster"; Goals = @("LeagueStart", "Mapping", "Bossing"); Budget = "Starter"; Proven = $true; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "All-rounder Chaos DoT caster from Act 1 through CI T15-T16 mapping." },
    @{ File = "Squirechair_Autobomber_1_0.json"; Name = "Duelist Squirechair Autobomber (PoE2 1.0)"; Playstyle = "Melee"; Goals = @("Mapping", "Party", "Bossing"); Budget = "Mid"; Proven = $true; Routine = "SquirechairRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "Summon Squire + Whirling Assault autobomber with dedicated SquirechairRoutine and party aura/banner support." },
    @{ File = "Witch_Minion_Varashta.json"; Name = "Witch Disciple of Varashta Minions"; Playstyle = "Minion"; Goals = @("LeagueStart", "Bossing", "Mapping"); Budget = "Starter"; Proven = $true; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Witch_ED_Lich_1_0_Endgame_CI.filter"; Summary = "Minion & Djinn Spectre setup with CI ES scaling." },
    @{ File = "Sorceress_Spark_CoC_Stormweaver.json"; Name = "Sorceress Spark CoC Stormweaver"; Playstyle = "Caster"; Goals = @("Mapping", "Bossing"); Budget = "High"; Proven = $true; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Witch_ED_Lich_1_0_Endgame_CI.filter"; Summary = "High-budget Spark + Cast on Critical Comet CI Stormweaver." },
    @{ File = "Witch_ED_Contagion_Lich.json"; Name = "Witch ED/Contagion Lich (Classic)"; Playstyle = "Caster"; Goals = @("LeagueStart", "Mapping"); Budget = "Starter"; Proven = $true; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Witch_ED_Lich_1_0_Campaign.filter"; Summary = "Classic Lich Essence Drain + Contagion + Dark Effigy profile." },
    @{ File = "Ranger_LightningArrow_Deadeye.json"; Name = "Ranger Lightning Arrow Deadeye"; Playstyle = "BowCrossbow"; Goals = @("LeagueStart", "Mapping"); Budget = "Starter"; Proven = $false; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "Fast bow mapper profile (experimental routine tuning)." },
    @{ File = "Mercenary_Crossbow_Witchhunter.json"; Name = "Mercenary Crossbow Witchhunter"; Playstyle = "BowCrossbow"; Goals = @("Bossing", "Mapping"); Budget = "Mid"; Proven = $false; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "Crossbow Witchhunter profile (experimental routine tuning)." },
    @{ File = "Monk_TempestFlurry_Invoker.json"; Name = "Monk Tempest Flurry Invoker"; Playstyle = "Melee"; Goals = @("Mapping", "Bossing"); Budget = "Mid"; Proven = $false; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "Quarterstaff Tempest Flurry Invoker profile (experimental routine tuning)." },
    @{ File = "Warrior_Sunder_Titan.json"; Name = "Warrior Sunder Titan"; Playstyle = "Melee"; Goals = @("LeagueStart", "Bossing"); Budget = "Starter"; Proven = $false; Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Summary = "Slam/Sunder Titan profile (experimental routine tuning)." }
)

function Test-PobReduxOnline {
    try {
        $resp = Invoke-WebRequest -Uri "http://127.0.0.1:7315/mcp" -Method Head -TimeoutSec 2 -ErrorAction Stop
        return $true
    } catch {
        return $false
    }
}

function Get-RoutineRecommendation([string]$ClassName, [string]$Ascendancy, [string]$MainSkill) {
    $combined = "$ClassName $Ascendancy $MainSkill"
    if ($combined -match "Duelist|Squire|Whirling Assault") {
        return @{ Routine = "SquirechairRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Status = "Dedicated IRoutine" }
    }
    if ($combined -match "Witch|Sorceress|Lich|Stormweaver|Varashta|Essence Drain|Spark|Minion") {
        return @{ Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Status = "Dedicated IRoutine" }
    }
    return @{ Routine = "ForbiddenRitesRoutine"; Filter = "ItemFilters/Shared_Lich_Squire_Meta_1_0.filter"; Status = "Experimental (generic fallback — tune skills in settings)" }
}

function Write-BuildGuideMarkdown {
    param(
        [string]$GuidePath,
        [string]$Name,
        [string]$SourceLabel,
        [string]$ClassName,
        [string]$Ascendancy,
        [string]$Summary,
        [string[]]$Keystones,
        [string[]]$TargetUniques,
        [string[]]$PreferredWeapons,
        [string[]]$Skills,
        [hashtable]$RoutineInfo,
        [string]$ProfileRelPath,
        [bool]$PobReduxOnline
    )
    $parent = Split-Path -Parent $GuidePath
    if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }

    $cliArgs = "--autostart --bot:ForbiddenRitesBot --routine:$($RoutineInfo.Routine) --mover:ForbiddenRitesMover"
    $ksList = if ($Keystones -and $Keystones.Count -gt 0) { ($Keystones | ForEach-Object { "- ``$_``" }) -join "`n" } else { "- *(None specified — customize in `BuildProfiles/` JSON)*" }
    $uniqList = if ($TargetUniques -and $TargetUniques.Count -gt 0) { ($TargetUniques | ForEach-Object { "- ``$_``" }) -join "`n" } else { "- *(Rare-driven gear — see `StatWeights` in profile JSON)*" }
    $weapList = if ($PreferredWeapons -and $PreferredWeapons.Count -gt 0) { ($PreferredWeapons -join ", ") } else { "Any" }
    $skillList = if ($Skills -and $Skills.Count -gt 0) { ($Skills | ForEach-Object { "- ``$_``" }) -join "`n" } else { "- *(Configure primary skills on your PoE2 skill bar or via `BuildProfile` stages)*" }
    $pobNote = if ($PobReduxOnline) {
        "- **PoB Redux (`:7315`)**: Detected **Online** — you can run `.agents/skills/poe2-pob-redux/SKILL.md` to compute exact DPS/EHP stat weights."
    } else {
        "- **PoB Redux (`:7315`)**: Optional (currently offline). Profile works standalone with default archetype weights."
    }

    $md = @"
# $Name — PoE2 Build Guide & Stack Setup

> **Source**: $SourceLabel
> **Class / Ascendancy**: ``$ClassName`` / ``$Ascendancy``
> **Generated Profile**: [``$ProfileRelPath``](../../$ProfileRelPath)

$Summary

---

## 1. Stack Configuration (Copy-Paste Ready)

| Setting | Value |
| :--- | :--- |
| **Build Profile** | ``$ProfileRelPath`` |
| **Recommended Routine** | ``$($RoutineInfo.Routine)`` *($($RoutineInfo.Status))* |
| **Recommended Loot Filter** | ``$($RoutineInfo.Filter)`` |
| **Preferred Weapon Classes** | ``$weapList`` |

### `Dpb2Supervisor` `Dpb2CliArguments` (`appsettings.json`)
```text
$cliArgs
```

### Sync Loot Filter (Optional)
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Sync-ItemFilters.ps1"
```

---

## 2. Key Skills & Gems
$skillList

## 3. Target Keystones & Passives
$ksList

## 4. Target Uniques
$uniqList

---

## 5. Next Steps
- **Load in DPB2**: Open `ForbiddenRitesBot` settings in DPB2 and select ``$ProfileRelPath``.
- **Review & Tune**: Adjust `LifeFlaskPercent`, `EnergyShieldSkillPercent`, and `ActiveTrade2League` in `ForbiddenRitesSettings`.
$pobNote
"@
    Set-Content -Path $GuidePath -Value $md -Encoding UTF8
}

function Invoke-RecommendationFlow {
    if (-not $NonInteractive -and $Mode -eq "Auto" -or ($Mode -eq "Recommend" -and -not $NonInteractive -and $Playstyle -eq "Any")) {
        Write-Host "`n=== PoE2 Build Recommender (4 Quick Questions) ===" -ForegroundColor Cyan
        $pAns = Read-Host "1) Playstyle? [1=Any, 2=Caster, 3=Minion, 4=Melee/Autobomber, 5=Bow/Crossbow] (default 1)"
        $Playstyle = switch ($pAns.Trim()) { "2" { "Caster" } "3" { "Minion" } "4" { "Melee" } "5" { "BowCrossbow" } default { "Any" } }

        $gAns = Read-Host "2) Primary Goal? [1=Any, 2=LeagueStart, 3=Bossing, 4=Mapping, 5=Party/Support] (default 1)"
        $Goal = switch ($gAns.Trim()) { "2" { "LeagueStart" } "3" { "Bossing" } "4" { "Mapping" } "5" { "Party" } default { "Any" } }

        $bAns = Read-Host "3) Budget? [1=Any, 2=Starter, 3=Mid, 4=High] (default 1)"
        $Budget = switch ($bAns.Trim()) { "2" { "Starter" } "3" { "Mid" } "4" { "High" } default { "Any" } }

        $rAns = Read-Host "4) Only show builds with a proven dedicated IRoutine? [Y/n] (default Y)"
        if ($rAns.Trim() -notmatch '^(n|no)$') { $ProvenOnly = $true }
    }

    $scored = foreach ($b in $BuildCatalog) {
        if ($ProvenOnly -and -not $b.Proven) { continue }
        $score = 0
        if ($Playstyle -eq "Any" -or $b.Playstyle -eq $Playstyle) { $score += 3 } else { continue }
        if ($Goal -eq "Any" -or ($b.Goals -contains $Goal)) { $score += 2 }
        if ($Budget -eq "Any" -or $b.Budget -eq $Budget) { $score += 1 }
        if ($b.Proven) { $score += 2 }
        [PSCustomObject]@{ Entry = $b; Score = $score }
    }

    $ranked = @($scored | Sort-Object -Property Score -Descending)
    if ($ranked.Count -eq 0) {
        $ranked = @($BuildCatalog | ForEach-Object { [PSCustomObject]@{ Entry = $_; Score = 0 } })
    }

    Write-Host "`nTop Recommended Builds:" -ForegroundColor Green
    for ($i = 0; $i -lt [Math]::Min(5, $ranked.Count); $i++) {
        $e = $ranked[$i].Entry
        $tag = if ($e.Proven) { "PROVEN" } else { "EXPERIMENTAL" }
        Write-Host ("  [{0}] {1} ({2} | {3} | {4})" -f ($i + 1), $e.Name, $e.Routine, $e.Budget, $tag)
        Write-Host ("      {0}" -f $e.Summary) -ForegroundColor DarkGray
    }

    $selectedIndex = 0
    if (-not $NonInteractive) {
        $pick = Read-Host "`nChoose build number to generate its guide & CLI snippet [1-$([Math]::Min(5, $ranked.Count))] (default 1)"
        if ($pick -match '^\d+$') {
            $idx = [int]$pick - 1
            if ($idx -ge 0 -and $idx -lt [Math]::Min(5, $ranked.Count)) { $selectedIndex = $idx }
        }
    }

    $chosen = $ranked[$selectedIndex].Entry
    $jsonPath = Join-Path $OutProfileDir $chosen.File
    $json = Get-Content $jsonPath -Raw | ConvertFrom-Json

    $safeName = [System.IO.Path]::GetFileNameWithoutExtension($chosen.File)
    $guidePath = Join-Path $OutGuideDir "$safeName.md"
    $routineInfo = @{ Routine = $chosen.Routine; Filter = $chosen.Filter; Status = $(if ($chosen.Proven) { "Dedicated IRoutine" } else { "Experimental" }) }
    $pobOnline = Test-PobReduxOnline

    $keystones = @($json.PassiveTargetNotables)
    $uniques = @()
    $weapons = @()
    foreach ($st in @($json.Stages)) {
        if ($st.TargetUniques) { $uniques += @($st.TargetUniques) }
        if ($st.PreferredWeaponClasses) { $weapons += @($st.PreferredWeaponClasses) }
    }
    $uniques = @($uniques | Select-Object -Unique)
    $weapons = @($weapons | Select-Object -Unique)

    Write-BuildGuideMarkdown -GuidePath $guidePath -Name $chosen.Name -SourceLabel "Recommended from BuildProfiles ($($chosen.File))" `
        -ClassName ([string]$json.Class) -Ascendancy ([string]$json.Ascendancy) -Summary $chosen.Summary `
        -Keystones $keystones -TargetUniques $uniques -PreferredWeapons $weapons -Skills @() `
        -RoutineInfo $routineInfo -ProfileRelPath "BuildProfiles/$($chosen.File)" -PobReduxOnline $pobOnline

    Write-Host "`n[OK] Guide generated: $guidePath" -ForegroundColor Green
    Write-Host "     Profile:       BuildProfiles/$($chosen.File)"
    Write-Host "     Routine:       $($chosen.Routine) | Filter: $($chosen.Filter)"
    return
}

# Interactive mode prompt if Mode == Auto and no Source supplied
if ($Mode -eq "Auto" -and [string]::IsNullOrWhiteSpace($Source)) {
    if ($NonInteractive) {
        $Mode = "Recommend"
    } else {
        Write-Host "=== DPB2Project PoE2 Build Creator ===" -ForegroundColor Cyan
        Write-Host "  [1] Recommend a build from our records (4 quick questions)"
        Write-Host "  [2] Import a Path of Building 2 (PoB2) share code"
        Write-Host "  [3] Import a pobb.in link (https://pobb.in/...)"
        Write-Host "  [4] Import a Mobalytics PoE2 build URL (https://mobalytics.gg/poe-2/builds/...)"
        Write-Host "  [5] Import a poe.ninja PoE2 builds URL (https://poe.ninja/poe2/builds...)"
        Write-Host "  [6] Import a local PoB2 XML file"
        $choice = Read-Host "Select option [1-6] (default 1)"
        switch ($choice.Trim()) {
            "2" { $Mode = "PobCode"; $Source = Read-Host "Paste PoB2 share code" }
            "3" { $Mode = "Pobbin"; $Source = Read-Host "Paste pobb.in URL" }
            "4" { $Mode = "Mobalytics"; $Source = Read-Host "Paste Mobalytics PoE2 build URL" }
            "5" { $Mode = "PoeNinja"; $Source = Read-Host "Paste poe.ninja PoE2 builds URL" }
            "6" { $Mode = "Xml"; $Source = Read-Host "Enter path to PoB2 XML file" }
            default { $Mode = "Recommend" }
        }
    }
} elseif ($Mode -eq "Auto" -and -not [string]::IsNullOrWhiteSpace($Source)) {
    if ($Source -match 'pobb\.in/') { $Mode = "Pobbin" }
    elseif ($Source -match 'mobalytics\.gg/poe-2/builds') { $Mode = "Mobalytics" }
    elseif ($Source -match 'poe\.ninja/poe2/builds') { $Mode = "PoeNinja" }
    elseif (Test-Path $Source -ErrorAction SilentlyContinue) { $Mode = "Xml" }
    else { $Mode = "PobCode" }
}

if ($Mode -eq "Recommend") {
    Invoke-RecommendationFlow
    exit 0
}

if ([string]::IsNullOrWhiteSpace($ProfileName)) {
    $ProfileName = if (-not $NonInteractive) {
        $ans = Read-Host "Enter a short ProfileName (e.g. My_Stormweaver_1_0)"
        if ([string]::IsNullOrWhiteSpace($ans)) { "Custom_PoE2_Build" } else { $ans.Trim() }
    } else { "Custom_PoE2_Build" }
}
$ProfileName = ($ProfileName -replace '[^A-Za-z0-9_\-]', '_')

$pobOnline = Test-PobReduxOnline
$exportScript = Join-Path $PSScriptRoot "Export-Pob2BuildProfile.ps1"

if ($Mode -eq "Pobbin") {
    $rawUrl = $Source.Trim().TrimEnd('/')
    if ($rawUrl -notmatch '/raw$') { $rawUrl = "$rawUrl/raw" }
    Write-Host "Fetching PoB2 share code from $rawUrl ..."
    $Source = (Invoke-WebRequest -Uri $rawUrl -UseBasicParsing -TimeoutSec 15).Content.Trim()
    $Mode = "PobCode"
}

if ($Mode -eq "PobCode" -or $Mode -eq "Xml") {
    if (-not (Test-Path $OutProfileDir)) { New-Item -ItemType Directory -Force -Path $OutProfileDir | Out-Null }
    if ($Mode -eq "PobCode") {
        & $exportScript -PobCode $Source -ProfileName $ProfileName -OutDir $OutProfileDir
    } else {
        & $exportScript -XmlPath $Source -ProfileName $ProfileName -OutDir $OutProfileDir
    }
    $outJson = Join-Path $OutProfileDir "$ProfileName.json"
    $prof = Get-Content $outJson -Raw | ConvertFrom-Json
    $weapons = @(); $uniques = @()
    foreach ($st in @($prof.Stages)) {
        if ($st.PreferredWeaponClasses) { $weapons += @($st.PreferredWeaponClasses) }
        if ($st.TargetUniques) { $uniques += @($st.TargetUniques) }
    }
    $routineInfo = Get-RoutineRecommendation -ClassName ([string]$prof.Class) -Ascendancy ([string]$prof.Ascendancy) -MainSkill ""
    $guidePath = Join-Path $OutGuideDir "$ProfileName.md"
    Write-BuildGuideMarkdown -GuidePath $guidePath -Name $ProfileName -SourceLabel "Imported from PoB2 ($Mode)" `
        -ClassName ([string]$prof.Class) -Ascendancy ([string]$prof.Ascendancy) -Summary "Generated from Path of Building 2 export." `
        -Keystones @($prof.PassiveTargetNotables) -TargetUniques ($uniques | Select-Object -Unique) `
        -PreferredWeapons ($weapons | Select-Object -Unique) -Skills @() `
        -RoutineInfo $routineInfo -ProfileRelPath "BuildProfiles/$ProfileName.json" -PobReduxOnline $pobOnline
    Write-Host "[OK] Created $outJson and $guidePath" -ForegroundColor Green
    exit 0
}

if ($Mode -eq "Mobalytics") {
    Write-Host "Fetching Mobalytics guide: $Source ..."
    $html = (Invoke-WebRequest -Uri $Source -UseBasicParsing -TimeoutSec 20 -Headers @{ "User-Agent" = "Mozilla/5.0" }).Content
    $m = [regex]::Match($html, 'window\.__PRELOADED_STATE__\s*=\s*(\{.*?\});\s*</script>', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    $guideTitle = $ProfileName
    $classGuess = "Witch"; $ascGuess = ""; $skills = @()
    if ($m.Success) {
        $stateJson = $m.Groups[1].Value
        $titleMatch = [regex]::Match($stateJson, '"title"\s*:\s*"([^"]+)"')
        if ($titleMatch.Success) { $guideTitle = $titleMatch.Groups[1].Value }
        foreach ($cls in @("Witch", "Sorceress", "Duelist", "Ranger", "Monk", "Mercenary", "Warrior")) {
            if ($stateJson -match "\b$cls\b") { $classGuess = $cls; break }
        }
        $skillMatches = [regex]::Matches($stateJson, '"name"\s*:\s*"([A-Z][A-Za-z0-9 ''\-]{2,32})"')
        $skills = @($skillMatches | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique -First 10)
    } else {
        Write-Warning "Could not locate window.__PRELOADED_STATE__ directly; generating starter template from URL metadata."
    }

    if (-not (Test-Path $OutProfileDir)) { New-Item -ItemType Directory -Force -Path $OutProfileDir | Out-Null }
    $outJson = Join-Path $OutProfileDir "$ProfileName.json"
    $profileObj = [ordered]@{
        ProfileName = $ProfileName
        Class = $classGuess
        Ascendancy = $ascGuess
        SourceUrl = $Source
        PassiveTargetNotables = @()
        Stages = @(
            [ordered]@{
                Name = "Campaign_To_Endgame"
                MinLevel = 1
                MaxLevel = 100
                RequiresChaosInoculation = $false
                TargetUniques = @()
                PreferredWeaponClasses = @()
                StatWeights = [ordered]@{ MaximumLife = 1.5; TotalElementalResistance = 1.2; MovementSpeed = 2.0 }
            }
        )
    }
    $profileObj | ConvertTo-Json -Depth 6 | Set-Content -Path $outJson -Encoding UTF8
    $routineInfo = Get-RoutineRecommendation -ClassName $classGuess -Ascendancy $ascGuess -MainSkill ($skills -join " ")
    $guidePath = Join-Path $OutGuideDir "$ProfileName.md"
    Write-BuildGuideMarkdown -GuidePath $guidePath -Name $guideTitle -SourceLabel "Mobalytics ($Source)" `
        -ClassName $classGuess -Ascendancy $ascGuess -Summary "Imported from Mobalytics PoE2 guide. Use AI skill ``poe2-mobalytics-builds`` for full variant-by-variant gem/passive extraction." `
        -Keystones @() -TargetUniques @() -PreferredWeapons @() -Skills $skills `
        -RoutineInfo $routineInfo -ProfileRelPath "BuildProfiles/$ProfileName.json" -PobReduxOnline $pobOnline
    Write-Host "[OK] Created $outJson and $guidePath" -ForegroundColor Green
    exit 0
}

if ($Mode -eq "PoeNinja") {
    if (-not (Test-Path $OutProfileDir)) { New-Item -ItemType Directory -Force -Path $OutProfileDir | Out-Null }
    $outJson = Join-Path $OutProfileDir "$ProfileName.json"
    $classGuess = "Witch"
    foreach ($cls in @("Witch", "Sorceress", "Duelist", "Ranger", "Monk", "Mercenary", "Warrior")) {
        if ($Source -match $cls) { $classGuess = $cls; break }
    }
    $profileObj = [ordered]@{
        ProfileName = $ProfileName
        Class = $classGuess
        Ascendancy = ""
        SourceUrl = $Source
        PassiveTargetNotables = @()
        Stages = @(
            [ordered]@{
                Name = "PoeNinja_Starter"
                MinLevel = 1
                MaxLevel = 100
                RequiresChaosInoculation = $false
                TargetUniques = @()
                PreferredWeaponClasses = @()
                StatWeights = [ordered]@{ MaximumLife = 1.5; MaximumEnergyShield = 1.2; TotalElementalResistance = 1.2; MovementSpeed = 2.0 }
            }
        )
    }
    $profileObj | ConvertTo-Json -Depth 6 | Set-Content -Path $outJson -Encoding UTF8
    $routineInfo = Get-RoutineRecommendation -ClassName $classGuess -Ascendancy "" -MainSkill ""
    $guidePath = Join-Path $OutGuideDir "$ProfileName.md"
    Write-BuildGuideMarkdown -GuidePath $guidePath -Name $ProfileName -SourceLabel "poe.ninja ($Source)" `
        -ClassName $classGuess -Ascendancy "" -Summary "Scaffolded from poe.ninja/poe2/builds. Run the AI skill ``poe2-ninja-builds`` to pull full meta consensus (support gems, spirit skills, anoints, keystones, and PoB2 import code)." `
        -Keystones @() -TargetUniques @() -PreferredWeapons @() -Skills @() `
        -RoutineInfo $routineInfo -ProfileRelPath "BuildProfiles/$ProfileName.json" -PobReduxOnline $pobOnline
    Write-Host "[OK] Created $outJson and $guidePath" -ForegroundColor Green
    exit 0
}
