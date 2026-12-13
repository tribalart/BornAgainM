# MelonLoader — fix after an "in-place" Steam version switch

Troubleshooting memo. Born on 2026-11-20 while switching the Steam branch prod (2.1.6 / Unity 2022.3)
↔ test (2.1.9 / Unity 6) **in the same install folder**.

## Symptoms (one or the other)
1. The interop generation crashes:
   ```
   [ERROR] Error Generating Interop Assemblies!
   System.NullReferenceException
      at Il2CppInterop.Generator.Passes.Pass11ComputeTypeSpecifics.ComputeSpecifics(...)
   ```
2. OR the generation is wrongly **skipped**, then when the mods load:
   ```
   [Il2CppAssemblyGenerator] Assembly is up to date. No Generation Needed.
   ...
   'BornAgainM' is missing the following dependencies: Il2CppRonin.Model, Assembly-CSharp, ...
   [ERROR] No Support Module Loaded!
   ```

## Root cause (verified)
The **in-place** version switch leaves a dirty state in the generator's shared folders.
MelonLoader **does not purge** `cpp2il_out` between two versions:
- Cpp2IL **overwrites** the DLLs with the same name but **leaves the orphans** of the other version.
  Concrete example: `EntitiesDb.dll` (ECS engine, **2.1.9 only**) stays in the `cpp2il_out`
  of a 2.1.6 build → Il2CppInterop merges contradictory types → `Pass11` NRE.
- `Config.cfg` keeps a `GameAssemblyHash`. If it still matches, MelonLoader **skips**
  the regeneration → `Il2CppAssemblies` stays empty → mods without dependencies + "No Support Module".

### It is NOT a v39 metadata / Unity 6 problem
Proven: the same `Pass11` NRE occurred on **prod 2.1.6 (metadata 31.1, Unity 2022.3)**,
an old and ordinary format. The common factor is the pollution of the folder, not the Unity version.

## THE FIX (the trio) — game closed
Empty these two folders + delete the hash cache, then relaunch:

```powershell
$ml = "C:\Program Files (x86)\Steam\steamapps\common\Born Again\MelonLoader"
Get-ChildItem "$ml\Dependencies\Il2CppAssemblyGenerator\Cpp2IL\cpp2il_out" -Force | Remove-Item -Recurse -Force
Get-ChildItem "$ml\Il2CppAssemblies" -Force | Remove-Item -Recurse -Force
Remove-Item "$ml\Dependencies\Il2CppAssemblyGenerator\Config.cfg" -Force
```

Then relaunch the game → clean regeneration.

## DO NOT touch
- `Mods\` (BornAgainM.dll, UnityExplorer, UniverseLib)
- `UserLibs\`, `Plugins\`
- `Dependencies\SupportModules\`
- The rest of `Dependencies\Il2CppAssemblyGenerator\` (Cpp2IL.exe, plugins, UnityDependencies)

## Check that it is fixed (in the log)
```
[Il2CppAssemblyGenerator] Assembly Generation Needed!      <- not "No Generation Needed"
...
[Il2CppAssemblyGenerator] Assembly Generation Successful!
...
Support Module Loaded: ...\SupportModules\Il2Cpp.dll
... BornAgainM v2.0.9 ... 2 Mods loaded.
[Patché] WorldObject.HitBy   (etc.)
```

## Prevention rule
At EVERY in-place Steam branch change → apply the trio BEFORE relaunching.
(And back up the dump of the version you are leaving if you want to keep it: it will be regenerated/overwritten.)

## If the Pass11 persists despite a clean cpp2il_out
Only then is it a real Il2CppInterop bug (1.5.1-ci.845 bundled by ML 0.7.3):
→ swap in a more recent Il2CppInterop/Cpp2IL build in `Dependencies\Il2CppAssemblyGenerator\`,
or third-party tools (mleem97 / leoms1408 Il2CppAssemblyFixer) on an already generated interop.

---

# 2nd pollution site: the CONTENT cache (maps) — outside Steam, outside MelonLoader

Symptom: after a version switch, prod **displays/loads the maps of the other version**
(and may crash when loading a map). The `Player.log` files may show NO crash
(clean shutdown, no dump) — this is normal, the native crash is not always flushed.

Cause: the game downloads its content (maps, atlas, definitions) into a **persistent** cache
that neither Steam nor MelonLoader cleans:
```
C:\Users\<user>\AppData\LocalLow\Unnamed Studios\Born Again\Data\
    *.map, packed.png/anim/json, manifest.json, latest.txt, *.strings.json ...
```
The data-sync reads the local `manifest.json`/`latest.txt` → logs "Game data is up to date" →
re-downloads nothing → reuses the maps written by the other version.
(The folder is not rewritten in full: only the "changed" files are, so
the maps of the other version remain.)

Fix: empty the content cache, then relaunch (the game re-downloads the right version):
```powershell
Remove-Item "C:\Users\PC1\AppData\LocalLow\Unnamed Studios\Born Again\Data" -Recurse -Force
```
Keep `Unity\` (services/analytics), `Clips\`, `.working`. At the next launch the log must
show a real re-download (no longer "up to date" if the server has another version).

## Recap: at EVERY in-place Steam version switch, 2 cleanups
1. Interop generator (Pass11 crash / No Support Module):
   `cpp2il_out` + `Il2CppAssemblies` + `Config.cfg`  (see top of the doc)
2. Content cache (maps of the wrong version / crash):
   `AppData\LocalLow\Unnamed Studios\Born Again\Data`
