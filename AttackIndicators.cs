using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
using Il2Cpp;
using Il2CppTMPro;
using Il2CppRonin.Model.Classes;
using Il2CppRonin.Model.Definitions;

namespace BornAgainM
{
    /// <summary>
    /// "Indicators" on/off button: brings back the game's own attack indicators (the line, circle and arc drawn
    /// while an enemy attack winds up) for every enemy attack.
    ///
    /// The game still draws them, attack by attack: Projectile / Aoe / Bomb / Slash.Setup only create the indicator
    /// when AttackDescriptor.Indicator is true, and AttackDescriptor.Parse reads that flag from "indicator" in
    /// packed.json, where almost every enemy attack has it off. ON sets the flag on the attack descriptors of the
    /// enemy definitions, in memory; OFF puts back the values the game loaded. Display only: nothing else reads it.
    /// </summary>
    internal class AttackIndicators
    {
        private const float BTN_Y = 337f, BTN_W = 110f; // right edge, above the Boss Map button
        private static readonly Color IdleColor = new(.45f, .3f, .25f, 1f), ActiveColor = new(.8f, .5f, .3f, 1f);

        private readonly MelonPreferences_Entry<bool> enabled;
        private readonly List<(AttackDescriptor desc, bool loaded)> attacks = new();   // enemy attacks, with the game's own value
        private GameObject buttonCanvas, toggleButton;
        private bool uiBuilt;

        public AttackIndicators()
        {
            enabled = MelonPreferences.CreateCategory("BornAgainM").CreateEntry("AttackIndicators", false);
        }

        public void Update()
        {
            if (uiBuilt) return;
            try
            {
                if (World.Instance == null) return;
                bool loaded = false;
                try { loaded = Il2Cpp.Library.Loaded; } catch { }
                if (!loaded) return;
                uiBuilt = true;
                Collect();
                BuildButton();
                Apply();
            }
            catch (Exception ex) { MelonLogger.Error($"[AttackIndicators] {ex}"); }
        }

        /// <summary>Every attack descriptor of the enemy definitions, once, with the flag as the game loaded it.</summary>
        private void Collect()
        {
            var all = Il2Cpp.Library.Definitions?._all;
            if (all == null) return;
            var seen = new HashSet<IntPtr>();
            for (int i = 0; i < all.Count; i++)
            {
                var def = all[i];
                if (def == null || def.TryCast<EnemyDefinition>() == null) continue;
                var list = def.Attacks;
                if (list == null) continue;
                for (int k = 0; k < list.Length; k++)
                {
                    var ad = list[k];
                    if (ad != null && seen.Add(ad.Pointer)) attacks.Add((ad, ad._Indicator_k__BackingField));
                }
            }
            MelonLogger.Msg($"[AttackIndicators] {attacks.Count} enemy attacks.");
            LogStyle();
        }

        /// <summary>The values the game draws its indicators with (Unity asset data, absent from the game code):
        /// logged once per launch so they can be kept (INDICATORS_NOTES.md).</summary>
        private static void LogStyle()
        {
            try
            {
                var c = Il2Cpp.Library.Color;
                var s = Il2Cpp.Library.Indicator;
                MelonLogger.Msg($"[AttackIndicators] colors: hostile {c.HostileColor}, hostileEffect {c.HostileEffectColor}, trueDamage {c.TrueDamageColor}, " +
                                $"benefitial {c.BenefitialColor}, altering {c.AlteringColor}, indifferent {c.IndifferentColor}, self {c.SelfColor}, alpha {c.IndicatorAlpha}");
                MelonLogger.Msg($"[AttackIndicators] sprites: circle {s.CircleSprites?.Length}, circleOutline {s.CircleOutlineSprites?.Length}, projectile {s.ProjectileSprites?.Length}");
            }
            catch (Exception ex) { MelonLogger.Warning($"[AttackIndicators] style: {ex.Message}"); }
        }

        private void Apply()
        {
            bool on = enabled.Value;
            foreach (var (desc, loaded) in attacks) desc._Indicator_k__BackingField = on || loaded;
            if (toggleButton) toggleButton.GetComponent<Image>().color = on ? ActiveColor : IdleColor;
        }

        private void OnToggle()
        {
            try { EventSystem.current?.SetSelectedGameObject(null); } catch { }
            try
            {
                enabled.Value = !enabled.Value;
                MelonPreferences.Save();
                Apply();
            }
            catch (Exception ex) { MelonLogger.Error($"[AttackIndicators] {ex}"); }
        }

        private void BuildButton()
        {
            buttonCanvas = new GameObject("AttackIndicatorsButtonCanvas");
            UnityEngine.Object.DontDestroyOnLoad(buttonCanvas);
            var cv = buttonCanvas.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = 10000;
            UiScale.Apply(buttonCanvas.AddComponent<CanvasScaler>());
            buttonCanvas.AddComponent<GraphicRaycaster>().blockingObjects = GraphicRaycaster.BlockingObjects.None;

            toggleButton = new GameObject("AttackIndicatorsBtn");
            toggleButton.transform.SetParent(buttonCanvas.transform, false);
            var r = toggleButton.AddComponent<RectTransform>();
            r.anchorMin = r.anchorMax = new Vector2(1, .5f);
            r.pivot = new Vector2(1, .5f);
            r.anchoredPosition = new Vector2(-10, BTN_Y);
            r.sizeDelta = new Vector2(BTN_W, 22);
            var img = toggleButton.AddComponent<Image>();
            img.color = IdleColor;
            var btn = toggleButton.AddComponent<Button>();
            btn.targetGraphic = img;
            var nav = btn.navigation; nav.mode = Navigation.Mode.None; btn.navigation = nav;
            btn.onClick.AddListener((UnityAction)OnToggle);

            var go = new GameObject("Txt");
            go.transform.SetParent(toggleButton.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            try { var fp = Il2Cpp.Library.Font.Main; tmp.font = fp.Font; tmp.fontSharedMaterial = fp.Material; } catch { }
            tmp.fontSize = 11;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Bold;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = false;
            tmp.text = "Indicators";
        }
    }
}
