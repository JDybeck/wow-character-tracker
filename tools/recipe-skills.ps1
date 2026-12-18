# Makes addon/WoWCharacterTracker/Data/RecipeSkills.lua: the skill each Forever recipe needs, by profession.
# The game doesn't say it for recipes already learned, so it comes from two places:
# - The recipe's item (Plans, Pattern, Formula...) in Forever's own game data on wago.tools, hotfixes
#   included: the skill the item asks for (ItemSparse RequiredSkillRank). This wins, because Wowhead
#   still shows Classic Era numbers that Forever lowered (Plans: Runed Copper Belt, 80 there, 55 here).
#   A recipe with two items that ask for different skills is left to Wowhead.
# - Wowhead's Forever profession lists: each recipe's "learnedat", kept only where Wowhead knows its
#   orange level (colors[0] above 1); otherwise learnedat is Wowhead's guess (the yellow level).
# Only recipes on Wowhead's Forever lists are kept (the game data still has Season of Discovery ones),
# and a skill of 1 (just knowing the profession) says nothing, so it's left out. The app reads the
# same file (Services/RecipeSkills.cs). Run it again when recipes change:
#   powershell -File tools\recipe-skills.ps1
param([string]$Build = "")
$ErrorActionPreference = "Stop"
$headers = @{ "User-Agent" = "WoWCharacterTracker" }

# The skill each recipe's item asks for, from Forever's game data: ["Profession|spell id"] = skill.
if (-not $Build) { $Build = (Invoke-RestMethod "https://wago.tools/api/builds" -Headers $headers).wowf[0].version }
Write-Host "wowf build $Build"
function Table($name) {
    (Invoke-WebRequest "https://wago.tools/db2/$name/csv?build=$Build&useHotfixes=1" -Headers $headers -UseBasicParsing).Content | ConvertFrom-Csv
}
$skillLines = @{ 171 = "Alchemy"; 164 = "Blacksmithing"; 333 = "Enchanting"; 202 = "Engineering"; 165 = "Leatherworking"
    197 = "Tailoring"; 186 = "Mining"; 185 = "Cooking"; 129 = "First Aid"; 356 = "Fishing" }
$recipeItems = @{}
foreach ($row in Table "Item") { if ($row.ClassID -eq "9") { $recipeItems[$row.ID] = $true } }
$needs = @{}
foreach ($row in Table "ItemSparse") {
    if ($recipeItems[$row.ID] -and [int]$row.RequiredSkillRank -gt 1 -and $skillLines.ContainsKey([int]$row.RequiredSkill)) {
        $needs[$row.ID] = @($skillLines[[int]$row.RequiredSkill], [int]$row.RequiredSkillRank)
    }
}
$teaches = @{} # TriggerType 6: the spell the item teaches
foreach ($row in Table "ItemEffect") { if ($row.TriggerType -eq "6" -and [int]$row.SpellID -gt 0) { $teaches[$row.ID] = [int]$row.SpellID } }
$fromItems = @{}; $twoWays = @{}
foreach ($row in Table "ItemXItemEffect") {
    $need = $needs[$row.ItemID]; $spell = $teaches[$row.ItemEffectID]
    if (-not $need -or -not $spell) { continue }
    $key = "$($need[0])|$spell"
    if ($fromItems.ContainsKey($key) -and $fromItems[$key] -ne $need[1]) { $twoWays[$key] = $true }
    $fromItems[$key] = $need[1]
}
foreach ($key in @($twoWays.Keys)) { $fromItems.Remove($key) }
Write-Host "$($fromItems.Count) recipes with an item"
$pages = [ordered]@{
    "Alchemy" = "professions/alchemy"; "Blacksmithing" = "professions/blacksmithing"; "Enchanting" = "professions/enchanting"
    "Engineering" = "professions/engineering"; "Leatherworking" = "professions/leatherworking"; "Tailoring" = "professions/tailoring"
    "Mining" = "professions/mining"; "Cooking" = "secondary-skills/cooking"; "First Aid" = "secondary-skills/first-aid"
    "Fishing" = "secondary-skills/fishing"
}

$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('-- The skill each Forever recipe needs, by profession: [recipe (spell) id] = skill. The game doesn''t')
$lines.Add('-- say it for recipes already learned, so this comes from the skill the recipe''s item asks for in')
$lines.Add('-- Forever''s game data, else Wowhead''s Forever profession lists (the "learnedat" of each recipe, kept')
$lines.Add('-- only where Wowhead knows the orange level, not its guess). Made by tools/recipe-skills.ps1, run it')
$lines.Add('-- again when recipes change. The app reads this file too (RecipeSkills.cs).')
$lines.Add('local ADDON, ns = ...')
$lines.Add('')
$lines.Add('ns.RECIPE_SKILLS = {')
$total = 0
foreach ($name in ($pages.Keys | Sort-Object)) {
    $html = (Invoke-WebRequest "https://www.wowhead.com/forever/spells/$($pages[$name])" -Headers $headers -UseBasicParsing).Content
    $start = $html.IndexOf('var listviewspells = [')
    if ($start -lt 0) { throw "No recipe list on Wowhead's $name page" }
    $end = $html.IndexOf('</script>', $start)
    $skills = @{}
    foreach ($entry in ($html.Substring($start, $end - $start) -split '\{"cat":' | Select-Object -Skip 1)) {
        $id = [regex]::Match($entry, '"id":(\d+)'); $learned = [regex]::Match($entry, '"learnedat":(\d+)'); $orange = [regex]::Match($entry, '"colors":\[(\d+)')
        if (-not $id.Success) { continue }
        $spell = [int]$id.Groups[1].Value
        if ($fromItems.ContainsKey("$name|$spell")) {
            $skills[$spell] = $fromItems["$name|$spell"]
        } elseif ($learned.Success -and $orange.Success -and [int]$orange.Groups[1].Value -gt 1 -and [int]$learned.Groups[1].Value -gt 1) {
            $skills[$spell] = [int]$learned.Groups[1].Value
        }
    }
    if ($skills.Count -eq 0) { continue }
    $lines.Add("  [""$name""] = {")
    $line = "   "
    foreach ($id in ($skills.Keys | Sort-Object)) {
        $part = " [$id]=$($skills[$id]),"
        if ($line.Length + $part.Length -gt 100) { $lines.Add($line); $line = "   " }
        $line += $part
    }
    $lines.Add($line)
    $lines.Add('  },')
    $total += $skills.Count
    Write-Host "$name $($skills.Count)"
}
$lines.Add('}')
$lines.Add('')
$lines.Add('-- The skill a recipe needs and its profession ("Blacksmithing", 125), or nil when it isn''t known.')
$lines.Add('-- Only on Classic clients: Retail reuses some of these spell ids with its own skill lines.')
$lines.Add('function ns.recipeSkill(id)')
$lines.Add('  if WOW_PROJECT_ID and WOW_PROJECT_MAINLINE and WOW_PROJECT_ID == WOW_PROJECT_MAINLINE then return nil end')
$lines.Add('  for profession, skills in pairs(ns.RECIPE_SKILLS) do')
$lines.Add('    local skill = skills[id]')
$lines.Add('    if skill then return skill, profession end')
$lines.Add('  end')
$lines.Add('  return nil')
$lines.Add('end')
$out = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\addon\WoWCharacterTracker\Data\RecipeSkills.lua"))
[IO.File]::WriteAllText($out, ($lines -join "`n") + "`n")
Write-Host "$total recipes written to $out"
