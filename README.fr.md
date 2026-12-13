# BornAgainM — état d'avancement

Version française et point d'avancement. La présentation d'origine, en anglais, est dans [README.md](README.md).

Mod [MelonLoader](https://melonwiki.xyz/#/) (C#, net6, IL2CPP) pour **Born Again**. Il **lit** le jeu pour afficher des informations et trie la banque. Il ne modifie aucune donnée du jeu.

Projet personnel d'apprentissage, écrit avec l'aide d'IA.

## Ce que fait le mod

- **Online Players** : liste des joueurs de la scène ; un clic ouvre le détail (stats, thread, blessings, équipement).
- **Boss Monitor** : les boss de la région, vivants, morts ou prêts à apparaître, avec leurs points de vie quand ils sont connus.
- **Boss Damage** : dégâts par attaquant sur chaque boss. Les dégâts sur la durée ne sont pas comptés.
- **DPS perso** : `NumPad +`, mesure sur 20 secondes, résumé dans le chat.
- **Tri de banque** : regroupe les objets identiques par échange de cases.
- **Boss Map** : carte du monde avec chaque boss à son point d'apparition et sa table de butin.

## Où nous en sommes (13/12/2026)

**Ce qui marche**
- Les six fonctions ci-dessus. C'est le mod le plus abouti des trois, le seul avec une release (`v2.0.10`).
- Compatible avec la nouvelle version du jeu (Giant Blade, Unity 6), Boss Monitor compris.
- Le projet compile sans erreur ni avertissement.

**Limites connues**
- Les dégâts sur la durée ne peuvent pas être attribués à un joueur côté client.
- Les tables de butin de la Boss Map peuvent être incomplètes.

**Ce qui reste**
- Rien de planifié : le mod est tenu à jour quand le jeu change.

## Installer et compiler

Voir [README.md](README.md) : télécharger `BornAgainM.dll` depuis les Releases et le poser dans `Mods`, ou régler `<GameDir>` dans `BornAgainM.csproj` puis `dotnet build -c Release`.

## Mods liés

- [BornAgainSandbox](https://github.com/tribalart/BornAgainSandbox) : serveur local dans le jeu.
- [BornAgainBot](https://github.com/tribalart/BornAgainBot) : bot de combat scripté.
