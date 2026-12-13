# BornAgainM — MelonLoader mod (C#, net6, IL2CPP) for Born Again. Read-only on the game (display) + bank sorting.

## Working rules (token economy — top priority)
- Minimalism: only read, search or run what the request requires. No exploration "just to see", no reading of a whole file if a range is enough.
- Do not load deferred tools, skills, agents or a browser without an explicit request.
- Game code: ALWAYS go through `gamemap/` (below). Never decompile, nor open Ghidra/dnSpy, nor read the game DLLs.
- Large files (`OnlinePlayersNative.cs` 1172 lines, `BossDamageNative.cs` 751 lines): `Grep` first, then `Read` with offset/limit.
- Short answers. Do not re-summarize what is already established.
- Style of explanations: short sentences, no long-winded sentences, no comparison table, no "both" answer (pick one), no video game metaphor, no unrequested acronym (e.g. "PC"), do not add an unrequested technical layer.
- Code: comments, names and log messages always in English (like the existing code).
- « on s'en fout » ("we don't care") = touch nothing: leave the point as it is, with no modification and no related action.
- Git: only authorized use = pushing project files (`.cs`, README…). Claude may propose a push after a modification, but only pushes after explicit validation from the user, every time. `git add` file by file (never `-A`, `.`, nor a folder). Never commit/push CLAUDE.md, BOSS_MAP_NOTES.md (nor any internal .md note other than README), .claude/, gamemap/, tools/, nor any config file or file of the map. Current branch.

- Release: a single GitHub release, `v2.0.10`, always the same one. Never change the version number (MelonInfo, tag), never create another release, do not touch the old ones. "release" = update `v2.0.10`: move the tag to HEAD (`git tag -f v2.0.10` + `git push -f origin v2.0.10`), replace the dll (`gh release upload v2.0.10 bin\Release\net6.0\BornAgainM.dll --clobber`), update the notes (`gh release edit`).

## Our code (root)
| File | Class(es) | Role / game hooks |
|---|---|---|
| Core.cs | Core (MelonMod) | entry point, creates the features, `Harmony.PatchAll`, `OnUpdate` tick |
| OnlinePlayersNative.cs | OnlinePlayersNative : ISideOverlay | player list + detail panel (stats, thread, blessings, equipment) |
| BossGuiNative.cs | BossMonitorNative | bosses of the zone, portrait, HP bar alive/dead |
| BossDamageNative.cs | BossHitPatch, BossDamageNative : ISideOverlay | `WorldObject.HitBy` patch → damage per attacker |
| DpsMeter.cs | DpsMeter | personal DPS over 20 s (NumPad +), summary in the chat |
| BankManager.cs | BankManager, AddBankSortButton, SortBank | `BankMenu.Setup` patch, sorting by slot swaps |
| SideOverlays.cs | SideOverlays | screen-edge buttons of the overlays |
| BossDefs.cs | BossDefs | boss names (Boss+Named flags, without Clone nor doors 10200-10300) |
| LootMapNative.cs | LootMapNative : ISideOverlay | "Boss Map" button: world map whatever the scene: reads `Data\overworld.map` at launch (`Data.OpenRead` + `MapFile.Read`), colors like `MinimapTexture.GetColor` (ground/object MeanColor) + boss sprites at the SpawnZones |
| LootTableData.cs | LootTableData | drop table: boss type → item types (names in comments); bag computed in game (`BagOf`: rarity / pet / hat); click on a Boss Map marker. Shared spawn Grug-Mant/Vika-Minci: `SharedSpawns` in LootMapNative |
Build: `dotnet build -c Release` (auto copy into `<GameDir>\Mods`, GameDir in the .csproj).
Boss Map (map, loot table, updating): `BOSS_MAP_NOTES.md`.
**Sandbox = separate mod** in `C:\Users\PC1\source\repos\BornAgainSandbox` (its own dll, its own CLAUDE.md). This project contains no Sandbox code: never add any to it, and never modify BornAgainSandbox from here. `gamemap/` and `tools/` stay here and serve both projects (`gamemap` junction in BornAgainSandbox): do not move or rename them.
Internal tool `tools/lootexport/LootExport.cs` (never published, in any form: neither csproj, nor call, nor mention in the repository files). To find IDs again: temporarily copy the file to the root, add `<Compile Include="LootExport.cs" />` to the csproj and `LootExport.Update();` in `Core.OnUpdate`, build, Ctrl+F11 in game → `<GameDir>\UserData\BornAgainM\LootExport\` (`items.png`, `bosses.png`, `containers.png`, `index.tsv`), then remove everything and rebuild.
Internal tool `tools/builddump/BuildDump.cs` (same rule: never published). Dump of the items/blessings (stats, attacks, ability, modifiers) and of the classes (stats, slots, crystal paths): `<Compile Include="tools\builddump\BuildDump.cs" />` in the csproj + `BuildDump.Update();` in `Core.OnUpdate`, build, Ctrl+F10 in game → `<GameDir>\UserData\BornAgainM\BuildDump\` (`items.jsonl`, `classes.jsonl`, `progress.txt`), then remove and rebuild. Never iterate over `Library.Definitions._all`/`All()` nor call computed getters by reflection (native crash): `Get(type)` over 1..65535 and named fields.
Steam / MelonLoader version memo: `MELON_version_switch_fix.md` (read only if there is a generation/loading problem).

## gamemap/ — map of the GameAssembly (BornAgain1 version, Ghidra + Il2CppDumper of 18/11/2026)
Names: `Namespace.Type$$Méthode` (types without a namespace: `WorldObject$$HitBy`). Game code only (Assembly-CSharp, Ronin.*, Zero.*, UnnamedStudios.*).
- `index.tsv` — `type  kind  namespace  assembly  base  fichier`. Find a type: Grep `^NomType\t` in gamemap/index.tsv.
- `types/<asm>/<ns>/<Type>.cs` — declaration (fields + offsets, methods + VA + slot). All assemblies, including Unity/System.
- `code/<asm>/<ns>/<Type>.c` — Ghidra pseudo-C per method, block `// ===== Type$$Méthode @VA` followed by `// calls:`, `// vcalls:`, `// called-by:`, `// string:`. Field accesses annotated `/*Type.champ*/`, virtual calls `/*vcall Type$$M*/`.
  Read a method: Grep `===== Type\$\$Méthode` (-n) in the file, then Read that range.
- `xref/callers.tsv` — `appelé  appelant  [virtual]`: Grep `^Type\$\$Méthode\t` = who calls it (includes virtual calls).
- `xref/calls.tsv` — `appelant  appelé  [virtual]`.
- `xref/fields.tsv` — `Type.champ  R|W  méthode`: Grep `^Type\.champ\t` = who reads/writes the field.
- Search by concept (e.g. minimap): Grep `-i` on the names in index.tsv, then types/, then code/.
Limits: calls via interface/delegate/UnityEvent are absent from the graph; a vcall is named by the method of the base slot (overrides are `Sous-classe$$M` in index/types); field annotation only when the type of the variable is inferred (parameters, this, loaded fields); no Unity data (prefabs, scenes) nor downloaded data.
Regenerate (new game version, Ghidra closed): `.\tools\gamemap\build.ps1` — do not run without a request.

## Git
`git` is in the user PATH (Visual Studio's git: `C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd`) → type `git ...` directly. Remote: github.com/tribalart/BornAgainM (master).
