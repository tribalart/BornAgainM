using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MelonLoader;
using UnityEngine;
using Il2CppRonin.Model.Definitions;
using Il2CppRonin.Model.Enums;

namespace BornAgainM
{
    /// <summary>
    /// Debug export (Ctrl+F11): writes contact sheets of every item sprite and every boss sprite, plus a
    /// TSV (sheet, cell, type, name, rarity, tier...) to UserData\BornAgainM\LootExport. Used to match
    /// the Wys loot-table image against the game's definitions.
    /// </summary>
    internal static class LootExport
    {
        private const int Cell = 48;   // px per cell in the sheets
        private const int Cols = 32;

        public static void Update()
        {
            if (Input.GetKeyDown(KeyCode.F11) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
            {
                try { Run(); }
                catch (Exception ex) { MelonLogger.Error("[LootExport] " + ex); }
            }
        }

        private static void Run()
        {
            var all = Il2Cpp.Library.Definitions?._all;
            if (all == null || all.Count == 0) { MelonLogger.Msg("[LootExport] definitions not loaded."); return; }

            string dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "BornAgainM", "LootExport");
            Directory.CreateDirectory(dir);

            var items = new List<(ObjectDefinition def, Sprite sp)>();
            var bosses = new List<(ObjectDefinition def, Sprite sp)>();
            var containers = new List<(ObjectDefinition def, Sprite sp)>();   // loot bags, chests
            const uint boss = (uint)ObjectFlags.Boss, named = (uint)ObjectFlags.Named, clone = (uint)ObjectFlags.Clone;

            for (int i = 0; i < all.Count; i++)
            {
                var def = all[i];
                if (def == null) continue;
                uint f = (uint)def.Flags;
                if (def.TryCast<ContainerDefinition>() != null)
                {
                    Sprite sp = null;
                    try { sp = Il2Cpp.DefinitionExtensions.GetDisplaySprite(def); } catch { }
                    if (sp != null) containers.Add((def, sp));
                }
                else if (def.TryCast<ItemDefinition>() != null)
                {
                    Sprite sp = null;
                    try { sp = Il2Cpp.DefinitionExtensions.GetDisplaySprite(def); } catch { }
                    if (sp != null) items.Add((def, sp));
                }
                else if ((f & boss) != 0 && (f & named) != 0 && (f & clone) == 0 && !(def.Type >= 10200 && def.Type <= 10300))
                {
                    Sprite sp = null;
                    try { sp = Il2Cpp.DefinitionExtensions.GetDisplaySprite(def); } catch { }
                    if (sp == null) { try { sp = Il2Cpp.DefinitionExtensions.GetPortraitSprite(def); } catch { } }
                    if (sp != null) bosses.Add((def, sp));
                }
            }

            var tsv = new StringBuilder("sheet\tcell\tcol\trow\ttype\tname\trarity\ttier\tslot\n");
            var cache = new Dictionary<IntPtr, Texture2D>();
            try
            {
                WriteSheet(Path.Combine(dir, "items.png"), "items", items, tsv, cache);
                WriteSheet(Path.Combine(dir, "bosses.png"), "bosses", bosses, tsv, cache);
                WriteSheet(Path.Combine(dir, "containers.png"), "containers", containers, tsv, cache);
            }
            finally
            {
                foreach (var t in cache.Values) if (t != null) UnityEngine.Object.Destroy(t);
            }
            File.WriteAllText(Path.Combine(dir, "index.tsv"), tsv.ToString(), Encoding.UTF8);
            MelonLogger.Msg($"[LootExport] {items.Count} items, {bosses.Count} bosses, {containers.Count} containers -> {dir}");
        }

        private static void WriteSheet(string path, string sheet, List<(ObjectDefinition def, Sprite sp)> list,
                                       StringBuilder tsv, Dictionary<IntPtr, Texture2D> cache)
        {
            int rows = Math.Max(1, (list.Count + Cols - 1) / Cols);
            int W = Cols * Cell, H = rows * Cell;
            var px = new Color32[W * H];
            var bg = new Color32(40, 40, 40, 255);
            var grid = new Color32(70, 70, 70, 255);
            for (int i = 0; i < px.Length; i++)
            {
                int x = i % W, y = i / W;
                px[i] = (x % Cell == 0 || y % Cell == 0) ? grid : bg;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var (def, sp) = list[i];
                int col = i % Cols, row = i / Cols;
                var item = def.TryCast<ItemDefinition>();
                tsv.Append(sheet).Append('\t').Append(i).Append('\t').Append(col).Append('\t').Append(row).Append('\t')
                   .Append(def.Type).Append('\t').Append(Clean(def.Name)).Append('\t')
                   .Append(item != null ? item.Rarity.ToString() : "").Append('\t')
                   .Append(item != null ? item.Tier.ToString() : "").Append('\t')
                   .Append(item != null ? item.SlotType.ToString() : "").Append('\n');
                try { Blit(sp, cache, px, W, H, col, row); }
                catch (Exception ex) { MelonLogger.Warning($"[LootExport] {def.Type} {def.Name}: {ex.Message}"); }
            }

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex).ToArray());
            UnityEngine.Object.Destroy(tex);
        }

        /// <summary>Copy the sprite (nearest-neighbour, fitted to the cell, 1px margin) into the sheet buffer.</summary>
        private static void Blit(Sprite sp, Dictionary<IntPtr, Texture2D> cache, Color32[] px, int W, int H, int col, int row)
        {
            var src = Readable(sp.texture, cache);
            var r = sp.textureRect;
            int sx = Mathf.RoundToInt(r.x), sy = Mathf.RoundToInt(r.y);
            int sw = Mathf.Max(1, Mathf.RoundToInt(r.width)), sh = Mathf.Max(1, Mathf.RoundToInt(r.height));
            var pix = src.GetPixels(sx, sy, sw, sh);

            int inner = Cell - 2;
            float scale = Math.Min((float)inner / sw, (float)inner / sh);
            if (scale >= 1f) scale = Mathf.Floor(scale);   // integer upscaling keeps pixel art crisp
            int dw = Mathf.Max(1, (int)(sw * scale)), dh = Mathf.Max(1, (int)(sh * scale));
            int ox = col * Cell + 1 + (inner - dw) / 2;
            int oy = H - (row + 1) * Cell + 1 + (inner - dh) / 2;   // texture origin is bottom-left

            for (int y = 0; y < dh; y++)
            {
                int ty = Math.Min(sh - 1, (int)(y / scale));
                for (int x = 0; x < dw; x++)
                {
                    int tx = Math.Min(sw - 1, (int)(x / scale));
                    Color c = pix[ty * sw + tx];
                    if (c.a < 0.05f) continue;
                    int di = (oy + y) * W + ox + x;
                    Color32 d = px[di];
                    float a = c.a;
                    px[di] = new Color32((byte)(c.r * 255 * a + d.r * (1 - a)), (byte)(c.g * 255 * a + d.g * (1 - a)),
                                         (byte)(c.b * 255 * a + d.b * (1 - a)), 255);
                }
            }
        }

        /// <summary>Atlas textures are not CPU-readable: copy through a RenderTexture once per texture.</summary>
        private static Texture2D Readable(Texture2D tex, Dictionary<IntPtr, Texture2D> cache)
        {
            if (cache.TryGetValue(tex.Pointer, out var copy)) return copy;
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            copy.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            cache[tex.Pointer] = copy;
            return copy;
        }

        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }
}
