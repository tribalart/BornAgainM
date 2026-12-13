# BornAgainM — mod MelonLoader (C#, net6, IL2CPP) pour Born Again. Lecture seule du jeu (affichage) + tri de banque.

## Règles de travail (économie de tokens — prioritaires)
- Minimalisme : ne lire, chercher ou lancer que ce que la demande exige. Pas d'exploration « pour voir », pas de lecture de fichier entier si une plage suffit.
- Ne pas charger d'outils différés, de skills, d'agents ou de navigateur sans demande explicite.
- Code du jeu : TOUJOURS passer par `gamemap/` (ci-dessous). Ne jamais décompiler, ni ouvrir Ghidra/dnSpy, ni lire les DLL du jeu.
- Gros fichiers (`OnlinePlayersNative.cs` 1172 l., `BossDamageNative.cs` 751 l.) : `Grep` d'abord, puis `Read` avec offset/limit.
- Réponses courtes. Ne pas re-résumer ce qui est déjà établi.
- Style des explications : phrases courtes, pas de phrases à rallonge, pas de tableau comparatif, pas de réponse « les deux » (trancher), pas de métaphore de jeu vidéo, pas de sigle non demandé (ex. « PC »), ne pas ajouter de couche technique non demandée.
- Code : commentaires, noms et messages de log toujours en anglais (comme le code existant).
- « on s'en fout » = ne touche à rien : laisser le point tel quel, sans modification ni action liée.
- Git : seul usage autorisé = pousser des fichiers du projet (`.cs`, README…). Claude peut proposer un push après une modification, mais ne pousse qu'après validation explicite de l'utilisateur, à chaque fois. `git add` fichier par fichier (jamais `-A`, `.`, ni dossier). Jamais de commit/push de CLAUDE.md, BOSS_MAP_NOTES.md (ni d'aucune note interne .md hors README), .claude/, gamemap/, tools/, ni d'aucun fichier de config ou de la carte. Branche actuelle.

- Release : une seule release GitHub, `v2.0.10`, toujours la même. Ne jamais changer de numéro de version (MelonInfo, tag), ne jamais créer d'autre release, ne pas toucher aux anciennes. « release » = mettre à jour `v2.0.10` : déplacer le tag sur HEAD (`git tag -f v2.0.10` + `git push -f origin v2.0.10`), remplacer le dll (`gh release upload v2.0.10 bin\Release\net6.0\BornAgainM.dll --clobber`), mettre à jour les notes (`gh release edit`).

## Notre code (racine)
| Fichier | Classe(s) | Rôle / hooks jeu |
|---|---|---|
| Core.cs | Core (MelonMod) | point d'entrée, crée les features, `Harmony.PatchAll`, tick `OnUpdate` |
| OnlinePlayersNative.cs | OnlinePlayersNative : ISideOverlay | liste joueurs + panneau détail (stats, thread, blessings, équipement) |
| BossGuiNative.cs | BossMonitorNative | boss de la zone, portrait, barre PV vivant/mort |
| BossDamageNative.cs | BossHitPatch, BossDamageNative : ISideOverlay | patch `WorldObject.HitBy` → dégâts par attaquant |
| DpsMeter.cs | DpsMeter | DPS perso 20 s (NumPad +), résumé dans le chat |
| BankManager.cs | BankManager, AddBankSortButton, SortBank | patch `BankMenu.Setup`, tri par swap de slots |
| SideOverlays.cs | SideOverlays | boutons de bord d'écran des overlays |
| BossDefs.cs | BossDefs | noms des boss (flags Boss+Named, sans Clone ni portes 10200-10300) |
| LootMapNative.cs | LootMapNative : ISideOverlay | bouton « Boss Map » : carte du monde quelle que soit la scène : lit `Data\overworld.map` au lancement (`Data.OpenRead` + `MapFile.Read`), couleurs comme `MinimapTexture.GetColor` (MeanColor sol/objet) + sprites des boss aux SpawnZones |
| LootTableData.cs | LootTableData | table des drops : type boss → types d'objets (noms en commentaire) ; sac calculé en jeu (`BagOf` : rareté / pet / hat) ; clic sur une pastille de la Boss Map. Spawn partagé Grug-Mant/Vika-Minci : `SharedSpawns` dans LootMapNative |
Build : `dotnet build -c Release` (copie auto dans `<GameDir>\Mods`, GameDir dans le .csproj).
Boss Map (carte, table de loot, mise à jour) : `BOSS_MAP_NOTES.md`.
**Sandbox = mod séparé** dans `C:\Users\PC1\source\repos\BornAgainSandbox` (son propre dll, son propre CLAUDE.md). Ce projet-ci ne contient aucun code Sandbox : n'y en ajouter jamais, et ne jamais modifier BornAgainSandbox depuis ici. `gamemap/` et `tools/` restent ici et servent aux deux projets (jonction `gamemap` dans BornAgainSandbox) : ne pas les déplacer ni les renommer.
Outil interne `tools/lootexport/LootExport.cs` (jamais publié, sous aucune forme : ni csproj, ni appel, ni mention dans les fichiers du dépôt). Pour retrouver des ID : copier temporairement le fichier à la racine, ajouter `<Compile Include="LootExport.cs" />` au csproj et `LootExport.Update();` dans `Core.OnUpdate`, build, Ctrl+F11 en jeu → `<GameDir>\UserData\BornAgainM\LootExport\` (`items.png`, `bosses.png`, `containers.png`, `index.tsv`), puis tout retirer et rebuild.
Outil interne `tools/builddump/BuildDump.cs` (même règle : jamais publié). Dump des objets/blessings (stats, attaques, ability, modificateurs) et des classes (stats, slots, crystal paths) : `<Compile Include="tools\builddump\BuildDump.cs" />` au csproj + `BuildDump.Update();` dans `Core.OnUpdate`, build, Ctrl+F10 en jeu → `<GameDir>\UserData\BornAgainM\BuildDump\` (`items.jsonl`, `classes.jsonl`, `progress.txt`), puis retirer et rebuild. Ne jamais parcourir `Library.Definitions._all`/`All()` ni appeler des getters calculés par réflexion (crash natif) : `Get(type)` sur 1..65535 et champs nommés.
Mémo version Steam / MelonLoader : `MELON_version_switch_fix.md` (ne lire que si problème de génération/chargement).

## gamemap/ — carte du GameAssembly (version BornAgain1, Ghidra + Il2CppDumper du 18/11/2026)
Noms : `Namespace.Type$$Méthode` (types sans namespace : `WorldObject$$HitBy`). Code jeu seulement (Assembly-CSharp, Ronin.*, Zero.*, UnnamedStudios.*).
- `index.tsv` — `type  kind  namespace  assembly  base  fichier`. Trouver un type : Grep `^NomType\t` dans gamemap/index.tsv.
- `types/<asm>/<ns>/<Type>.cs` — déclaration (champs + offsets, méthodes + VA + slot). Tous assemblies, y compris Unity/System.
- `code/<asm>/<ns>/<Type>.c` — pseudo-C Ghidra par méthode, bloc `// ===== Type$$Méthode @VA` suivi de `// calls:`, `// vcalls:`, `// called-by:`, `// string:`. Accès champs annotés `/*Type.champ*/`, appels virtuels `/*vcall Type$$M*/`.
  Lire une méthode : Grep `===== Type\$\$Méthode` (-n) dans le fichier, puis Read de cette plage.
- `xref/callers.tsv` — `appelé  appelant  [virtual]` : Grep `^Type\$\$Méthode\t` = qui l'appelle (inclut les appels virtuels).
- `xref/calls.tsv` — `appelant  appelé  [virtual]`.
- `xref/fields.tsv` — `Type.champ  R|W  méthode` : Grep `^Type\.champ\t` = qui lit/écrit le champ.
- Recherche par concept (ex. minimap) : Grep `-i` sur les noms dans index.tsv, puis types/, puis code/.
Limites : appels via interface/delegate/UnityEvent absents du graphe ; un vcall est nommé par la méthode du slot de base (les overrides sont `Sous-classe$$M` dans index/types) ; annotation des champs seulement quand le type de la variable est déduit (paramètres, this, champs chargés) ; pas de données Unity (prefabs, scènes) ni de données téléchargées.
Régénérer (nouvelle version du jeu, Ghidra fermé) : `.\tools\gamemap\build.ps1` — ne pas lancer sans demande.

## Git
`git` est dans le PATH utilisateur (git de Visual Studio : `C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd`) → taper `git ...` directement. Remote : github.com/tribalart/BornAgainM (master).
