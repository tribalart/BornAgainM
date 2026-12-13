# MelonLoader — fix après un switch de version Steam « en place »

Mémo de dépannage. Né le 2026-11-20 en passant la branche Steam prod (2.1.6 / Unity 2022.3)
↔ test (2.1.9 / Unity 6) **dans le même dossier d'install**.

## Symptômes (l'un ou l'autre)
1. La génération d'interop plante :
   ```
   [ERROR] Error Generating Interop Assemblies!
   System.NullReferenceException
      at Il2CppInterop.Generator.Passes.Pass11ComputeTypeSpecifics.ComputeSpecifics(...)
   ```
2. OU la génération est **sautée** à tort, puis au chargement des mods :
   ```
   [Il2CppAssemblyGenerator] Assembly is up to date. No Generation Needed.
   ...
   'BornAgainM' is missing the following dependencies: Il2CppRonin.Model, Assembly-CSharp, ...
   [ERROR] No Support Module Loaded!
   ```

## Cause racine (vérifiée)
Le switch de version **en place** laisse un état sale dans les dossiers partagés du générateur.
MelonLoader **ne purge pas** `cpp2il_out` entre deux versions :
- Cpp2IL **écrase** les DLLs de même nom mais **laisse les orphelines** de l'autre version.
  Ex. concret : `EntitiesDb.dll` (moteur ECS, **uniquement 2.1.9**) reste dans le `cpp2il_out`
  d'un build 2.1.6 → Il2CppInterop fusionne des types contradictoires → `Pass11` NRE.
- `Config.cfg` garde un `GameAssemblyHash`. S'il correspond encore, MelonLoader **saute**
  la régénération → `Il2CppAssemblies` reste vide → mods sans dépendances + « No Support Module ».

### Ce n'est PAS un problème de métadonnées v39 / Unity 6
Prouvé : le même `Pass11` NRE s'est produit sur **prod 2.1.6 (métadonnées 31.1, Unity 2022.3)**,
un format ancien et banal. Le facteur commun est la pollution du dossier, pas la version Unity.

## LE FIX (le trio) — jeu fermé
Vider ces deux dossiers + supprimer le cache de hash, puis relancer :

```powershell
$ml = "C:\Program Files (x86)\Steam\steamapps\common\Born Again\MelonLoader"
Get-ChildItem "$ml\Dependencies\Il2CppAssemblyGenerator\Cpp2IL\cpp2il_out" -Force | Remove-Item -Recurse -Force
Get-ChildItem "$ml\Il2CppAssemblies" -Force | Remove-Item -Recurse -Force
Remove-Item "$ml\Dependencies\Il2CppAssemblyGenerator\Config.cfg" -Force
```

Puis relancer le jeu → régénération propre.

## NE PAS toucher
- `Mods\` (BornAgainM.dll, UnityExplorer, UniverseLib)
- `UserLibs\`, `Plugins\`
- `Dependencies\SupportModules\`
- Le reste de `Dependencies\Il2CppAssemblyGenerator\` (Cpp2IL.exe, plugins, UnityDependencies)

## Vérifier que c'est réparé (dans le log)
```
[Il2CppAssemblyGenerator] Assembly Generation Needed!      <- pas "No Generation Needed"
...
[Il2CppAssemblyGenerator] Assembly Generation Successful!
...
Support Module Loaded: ...\SupportModules\Il2Cpp.dll
... BornAgainM v2.0.9 ... 2 Mods loaded.
[Patché] WorldObject.HitBy   (etc.)
```

## Règle de prévention
À CHAQUE changement de branche Steam en place → appliquer le trio AVANT de relancer.
(Et sauvegarder le dump de la version qu'on quitte si on veut le garder : il sera régénéré/écrasé.)

## Si le Pass11 persiste malgré un cpp2il_out propre
Alors seulement, c'est un vrai bug Il2CppInterop (1.5.1-ci.845 bundlé par ML 0.7.3) :
→ swap d'un build Il2CppInterop/Cpp2IL plus récent dans `Dependencies\Il2CppAssemblyGenerator\`,
ou outils tiers (mleem97 / leoms1408 Il2CppAssemblyFixer) sur un interop déjà généré.

---

# 2e site de pollution : le cache de CONTENU (maps) — hors Steam, hors MelonLoader

Symptôme : après un switch de version, la prod **affiche/charge les maps de l'autre version**
(et peut crasher au chargement d'une map). Les `Player.log` peuvent ne montrer AUCUN crash
(fermeture propre, pas de dump) — c'est normal, le crash natif n'est pas toujours flushé.

Cause : le jeu télécharge son contenu (maps, atlas, définitions) dans un cache **persistant**
que ni Steam ni MelonLoader ne nettoient :
```
C:\Users\<user>\AppData\LocalLow\Unnamed Studios\Born Again\Data\
    *.map, packed.png/anim/json, manifest.json, latest.txt, *.strings.json ...
```
Le data-sync lit `manifest.json`/`latest.txt` locaux → logue « Game data is up to date » →
ne re-télécharge rien → réutilise les maps écrites par l'autre version.
(Le dossier n'est pas réécrit en entier : seuls les fichiers « changés » le sont, donc
les maps de l'autre version restent.)

Fix : vider le cache de contenu, puis relancer (le jeu re-télécharge la bonne version) :
```powershell
Remove-Item "C:\Users\PC1\AppData\LocalLow\Unnamed Studios\Born Again\Data" -Recurse -Force
```
Garder `Unity\` (services/analytics), `Clips\`, `.working`. Au prochain lancement le log doit
montrer un vrai re-téléchargement (plus « up to date » si le serveur a une autre version).

## Récap : à CHAQUE switch de version Steam en place, 2 nettoyages
1. Générateur interop (plantage Pass11 / No Support Module) :
   `cpp2il_out` + `Il2CppAssemblies` + `Config.cfg`  (voir haut du doc)
2. Cache de contenu (maps de la mauvaise version / crash) :
   `AppData\LocalLow\Unnamed Studios\Born Again\Data`
