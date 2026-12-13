using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using MelonLoader;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppRonin.Model.Classes;
using Il2CppRonin.Model.Definitions;
using Il2CppRonin.Model.GameActions;
using Il2CppRonin.Model.Modifiers;
using Il2CppRonin.Model.Structs;

namespace BornAgainM
{
    /// <summary>
    /// Debug export (Ctrl+F10): items (stats, attacks, ability, modifiers), blessings and character classes
    /// (stats, slots, crystal paths) as JSON lines in UserData\BornAgainM\BuildDump. Looks every type up
    /// (Library.Definitions.Get) and reads named fields only, like the Sandbox item catalog.
    /// </summary>
    internal static class BuildDump
    {
        public static void Update()
        {
            if (Input.GetKeyDown(KeyCode.F10) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
            {
                try { Run(); }
                catch (Exception ex) { MelonLogger.Error("[BuildDump] " + ex); }
            }
        }

        private static void Run()
        {
            var lib = Il2Cpp.Library.Definitions;
            if (lib == null) { MelonLogger.Msg("[BuildDump] definitions not loaded."); return; }
            string dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "BornAgainM", "BuildDump");
            Directory.CreateDirectory(dir);
            string progress = Path.Combine(dir, "progress.txt");
            MelonLogger.Msg("[BuildDump] start");

            var items = new StringBuilder();
            var classes = new StringBuilder();
            int ni = 0, nc = 0;
            for (int t = 1; t <= ushort.MaxValue; t++)
            {
                ObjectDefinition def = null;
                try { def = lib.Get((ushort)t); } catch { }
                if (def == null || def.Type != t) continue;

                var ch = def.TryCast<CharacterDefinition>();
                var it = ch == null ? def.TryCast<ItemDefinition>() : null;
                if (ch == null && it == null) continue;
                File.WriteAllText(progress, $"{t}\t{def.Name}");   // survives a native crash

                var sb = new StringBuilder("{");
                try
                {
                    Prop(sb, "type", t, true);
                    Prop(sb, "name", def.Name);
                    Prop(sb, "stats", StatsJson(def.Pointer, STATS_OFFSET), true);
                    if (ch != null) { WriteClass(sb, ch); classes.Append(sb).Append("}\n"); nc++; }
                    else { WriteItem(sb, it); items.Append(sb).Append("}\n"); ni++; }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[BuildDump] {t} {def.Name}: {ex.Message}");
                }
            }
            File.WriteAllText(Path.Combine(dir, "items.jsonl"), items.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "classes.jsonl"), classes.ToString(), Encoding.UTF8);
            MelonLogger.Msg($"[BuildDump] {ni} items, {nc} classes -> {dir}");
        }

        // ---- items ----

        private static void WriteItem(StringBuilder sb, ItemDefinition it)
        {
            Prop(sb, "kind", it.TryCast<BlessingDefinition>() != null ? "blessing" : "item");
            Prop(sb, "slot", it.SlotType.ToString());
            Prop(sb, "archetype", it.SlotArchetype.ToString());
            Prop(sb, "rarity", it.Rarity.ToString());
            Prop(sb, "tier", it.Tier);
            Prop(sb, "rateOfFire", it.RateOfFire);
            Prop(sb, "description", it.Description);
            Prop(sb, "modifiers", Modifiers(it.Modifiers), true);
            Prop(sb, "attacks", Attacks(it.Attacks), true);

            var cyc = new StringBuilder("[");
            try
            {
                var bc = it.BasicCycle;
                if (bc != null)
                    for (int i = 0; i < bc.Length; i++)
                    {
                        var c = bc[i];
                        if (i > 0) cyc.Append(',');
                        if (c == null) { cyc.Append("null"); continue; }
                        cyc.Append('{');
                        Prop(cyc, "rof", c.RateOfFire, true);
                        Prop(cyc, "actions", Actions(c.Actions, 0), true);
                        cyc.Append('}');
                    }
            }
            catch { }
            Prop(sb, "basicCycle", cyc.Append(']').ToString(), true);

            Ability ab = null;
            try { ab = it.Ability; } catch { }
            if (ab != null)
            {
                var a = new StringBuilder("{");
                Prop(a, "name", ab.Name);
                Prop(a, "cooldownMs", ab.Cooldown);
                Prop(a, "charges", ab.Charges);
                Prop(a, "actions", Actions(ab.Actions, 0), true);
                Prop(sb, "ability", a.Append('}').ToString(), true);
            }
        }

        private static string Attacks(Il2CppReferenceArray<AttackDescriptor> attacks)
        {
            if (attacks == null) return "[]";
            var sb = new StringBuilder("[");
            for (int i = 0; i < attacks.Length; i++)
            {
                var a = attacks[i];
                if (i > 0) sb.Append(',');
                if (a == null) { sb.Append("null"); continue; }
                sb.Append('{');
                Prop(sb, "i", i, true);
                Prop(sb, "min", a.MinDamage);
                Prop(sb, "max", a.MaxDamage);
                Prop(sb, "count", a.Count);
                Prop(sb, "hitCount", a.HitCount);
                Prop(sb, "armorDamage", a.ArmorDamage);
                Prop(sb, "trueDamage", a.TrueDamage);
                Prop(sb, "pierces", a.Pierces);
                Prop(sb, "healing", a.HasHealing);
                Prop(sb, "speed", a.Speed);
                Prop(sb, "lifetimeMs", a.Lifetime);
                Prop(sb, "radius", a.Radius);
                Prop(sb, "delayMs", a.Delay);
                Prop(sb, "onHit", Actions(a.OnHit, 0), true);
                sb.Append('}');
            }
            return sb.Append(']').ToString();
        }

        /// <summary>Game actions: attack index, delays (nested), others as type + simple fields.</summary>
        private static string Actions(Il2CppReferenceArray<GameAction> actions, int depth)
        {
            if (actions == null || depth > 5) return "[]";
            var sb = new StringBuilder("[");
            bool first = true;
            foreach (var act in actions)
            {
                if (act == null) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('{');
                var atk = act.TryCast<AttackGameAction>();
                var del = act.TryCast<DelayedGameAction>();
                if (atk != null)
                {
                    Prop(sb, "attack", atk.Index, true);
                }
                else if (del != null)
                {
                    Prop(sb, "delayMs", del.Duration, true);
                    Prop(sb, "actions", Actions(del.Actions, depth + 1), true);
                }
                else Simple(sb, act);
                sb.Append('}');
            }
            return sb.Append(']').ToString();
        }

        private static string Modifiers(Il2CppReferenceArray<Modifier> mods)
        {
            if (mods == null) return "[]";
            var sb = new StringBuilder("[");
            bool first = true;
            foreach (var m in mods)
            {
                if (m == null) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('{');
                Simple(sb, m);
                // triggered/conditional effects: what they actually do
                Il2CppReferenceArray<GameAction> acts = null;
                try
                {
                    var tm = m.TryCast<TriggerModifier>();
                    if (tm != null) acts = tm.Actions;
                    else { var cm = m.TryCast<ConditionModifier>(); if (cm != null) acts = cm.Actions; }
                }
                catch { }
                if (acts != null) Prop(sb, "actions", Actions(acts, 0), true);
                sb.Append('}');
            }
            return sb.Append(']').ToString();
        }

        // ---- classes ----

        private static void WriteClass(StringBuilder sb, CharacterDefinition ch)
        {
            Prop(sb, "max", StatsJson(ch.Pointer, MAX_OFFSET), true);
            Prop(sb, "rateOfFire", ch.RateOfFire);
            Prop(sb, "weaponType", ch.WeaponType.ToString());
            var slots = new StringBuilder("[");
            if (ch.SlotTypes != null)
                for (int i = 0; i < ch.SlotTypes.Length; i++) { if (i > 0) slots.Append(','); slots.Append(Str(ch.SlotTypes[i].ToString())); }
            Prop(sb, "slots", slots.Append(']').ToString(), true);

            var paths = new StringBuilder("[");
            var arr = ch.CrystalPaths?._paths;
            if (arr != null)
                for (int i = 0; i < arr.Length; i++)
                {
                    var p = arr[i];
                    if (i > 0) paths.Append(',');
                    if (p == null) { paths.Append("null"); continue; }
                    paths.Append('{');
                    Prop(paths, "id", p.Id);
                    Prop(paths, "root", p.Root);
                    Prop(paths, "choice", p.Choice);
                    Prop(paths, "fancy", p.Fancy);
                    Prop(paths, "count", p.Count);
                    Prop(paths, "direction", p.Direction.ToString());
                    var st = new StringBuilder("[");
                    if (p.Styles != null)
                        for (int k = 0; k < p.Styles.Length; k++) { if (k > 0) st.Append(','); st.Append(Str(p.Styles[k].ToString())); }
                    Prop(paths, "styles", st.Append(']').ToString(), true);
                    Prop(paths, "modifiers", Modifiers(p.Modifiers), true);
                    paths.Append('}');
                }
            Prop(sb, "crystalPaths", paths.Append(']').ToString(), true);
        }

        // ---- helpers ----

        // Stats is a fixed buffer of 6 ints (StatType order) that the wrapper reads wrong: read raw memory.
        private const int STATS_OFFSET = 0x38;   // ObjectDefinition.<Stats>
        private const int MAX_OFFSET = 0xE0;     // CharacterDefinition.<Max>

        private static string StatsJson(IntPtr obj, int offset)
        {
            int R(int k) => System.Runtime.InteropServices.Marshal.ReadInt32(obj + offset + 4 * k);
            return $"{{\"def\":{R(0)},\"dex\":{R(1)},\"hp\":{R(2)},\"spd\":{R(3)},\"str\":{R(4)},\"vig\":{R(5)}}}";
        }

        /// <summary>Runtime type name + its primitive/enum/string fields (field-backed properties only, never computed getters).</summary>
        private static void Simple(StringBuilder sb, Il2CppSystem.Object o)
        {
            string full = "";
            try { full = o.GetIl2CppType().FullName ?? ""; } catch { }
            Prop(sb, "$type", full.Substring(full.LastIndexOf('.') + 1));
            Type mt = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                mt = asm.GetType("Il2Cpp" + full, false);
                if (mt != null) break;
            }
            if (mt == null) return;
            object real;
            try { real = Activator.CreateInstance(mt, o.Pointer); } catch { return; }
            for (var ct = mt; ct != null && ct.FullName != "Il2CppSystem.Object"; ct = ct.BaseType)
                foreach (var pi in ct.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (ct.GetField("NativeFieldInfoPtr_" + pi.Name, BindingFlags.NonPublic | BindingFlags.Static) == null) continue;
                    var pt = pi.PropertyType;
                    bool arr = pt.IsGenericType && pt.Name.StartsWith("Il2CppStructArray");
                    if (!(pt.IsPrimitive || pt.IsEnum || pt == typeof(string) || arr)) continue;
                    string name = pi.Name;
                    if (name.EndsWith("_k__BackingField")) name = name.Substring(1, name.Length - 1 - "_k__BackingField".Length);
                    object v;
                    try { v = pi.GetValue(real); } catch { continue; }
                    if (arr)
                    {
                        var a = new StringBuilder("[");
                        bool f = true;
                        if (v is System.Collections.IEnumerable e)
                            foreach (var x in e) { if (!f) a.Append(','); f = false; a.Append(Val(x)); }
                        Prop(sb, name, a.Append(']').ToString(), true);
                    }
                    else Prop(sb, name, Val(v), true);
                }
        }

        private static string Val(object v)
        {
            if (v == null) return "null";
            if (v is string s) return Str(s);
            if (v is bool b) return b ? "true" : "false";
            if (v.GetType().IsEnum) return Str(v.ToString());
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static void Prop(StringBuilder sb, string name, object v, bool raw = false)
        {
            char last = sb.Length > 0 ? sb[sb.Length - 1] : '{';
            if (last != '{' && last != '[') sb.Append(',');
            sb.Append('"').Append(name).Append("\":");
            sb.Append(raw && v is string r ? r : Val(v));
        }

        private static string Str(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c < 32) sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
