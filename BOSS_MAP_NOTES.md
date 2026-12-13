# Boss Map — maintenance notes

Files: `LootMapNative.cs` (map + loot banner + tooltip), `LootTableData.cs` (drop table).

## How it works in game (no external file)
- **World map**: read once at launch from `Data\overworld.map` (`Data.OpenRead` + `MapFile.Read`),
  as soon as `Library.Loaded`. Independent of the current scene (the game itself only loads the map of the scene).
  Colors computed like `MinimapTexture.GetColor`: MeanColor of the object (except `HideMinimap`) blended with the
  ground by `TransparentRatio`, otherwise MeanColor of the ground. Texel (x+1, y+1) = tile (x, y) relative to
  `Header.ContentCoords`. Texture in `HideFlags.HideAndDontSave` (otherwise destroyed by `UnloadUnusedAssets`).
- **Bosses of the map**: SpawnZones of the map file, same rule as `BossSpawnTable` (zone with a single type,
  `MinionRequirement != 0`, without a lock). The log shows the list: `[LootMapNative] world map loaded: ...`.
- **Sprites, names, tooltip**: always reread from the game (`GetDefinition`, `GetDisplaySprite`,
  `Tooltip.Builder.Build` + `TooltipExtensions.BuildItem(ItemValue(type, 1))`, closing with `builder.Return`).
- The client contains **no drop table** (`LootData` empty, nothing in `packed.json`): the
  boss → items list is entered by hand in `LootTableData.cs`.

## Hard-coded data (to review after a game update)
| Where | What |
|---|---|
| `LootTableData.Drops` | boss type → list of item types (the bag is **not** stored, it is computed in game). |
| `LootMapNative.TIER_BAGS` | ContainerDefinition of each bag: 0 Mythic 9741, 1 Rare 9737, 2 Pet Basket 9739, 3 Hat Bag 9738, 4 Crystal Box 9735, 5 Exalted 9742, 6 Epic 9736. |
| `LootMapNative.TIER_ORDER` | display order: Exalted, Mythic, Epic, Rare, Pet, Hat, Crystal. |
| `LootMapNative.SharedSpawns` | map spawner → displayed bosses (by definition **name**): `Peaks Spawner` → Grug-Mant + Vika-Minci; `Hydra` → Hydra Head. |
| `LootMapNative.ExtraBosses` | bosses absent from the SpawnZones ("event"), placed by hand in tiles: Djinn (290,322), Mysterious Head (563,315), Giant Boar (398,303). |
| `LootMapNative.DungeonBosses` | column at the top left: Lord Hammurabi, Lord Cicero, Lady Valeria, Mannah, Boggo. |

## Bag rule (computed in game: `LootMapNative.BagOf`)
Rarity (`ItemDefinition.Rarity`): Exalted → Exalted Chest, Mythic → Mythic Chest, Epic → Epic Chest,
Rare → Rare Chest; otherwise by type: `PetDefinition` → Pet Basket, `HatDefinition` → Hat Bag, the rest
(crystals) → Crystal Box. Computation done only once for the whole table (`lootRows` cache, as well as
sprites and names); the log reports the non-crystal items that fell into the Crystal Box
(`[LootMapNative] loot table: ...`).

## Add / fix a drop
1. Find the ID (type) of the item from its in-game name.
2. Add it to the boss's list in `LootTableData.cs` (keep the name in a comment); the bag is automatic.
3. Close the game (the DLL is locked) then `dotnet build -c Release`.

## Place a boss by hand (ExtraBosses)
Take a screenshot of the Boss Map, locate two markers with known coordinates (e.g. Djinn and Mysterious
Head), deduce the scale s (px/tile) and the origin from them: `x_screen = a + (x + 1,5)·s`,
`y_screen = b − (y + 1,5)·s`; invert for the desired point. Precision ≈ 1 tile.

## Origin of the current table
Established outside the game from Wys's "loottable" image (world bosses) by automatic comparison of the
icons with the game's sprites, then corrected by hand in game (Sand Eater,
Bhognin, Djinn, Giant Boar, Grug/Vika…). Dungeon bosses added according to the rarity of the items.
Deliberately not covered: seasonal event bosses, out-of-game / test items.
