using System;
using System.Linq;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using Il2Cpp;
using Il2CppRonin.Model.Simulation;
using Il2CppRonin.Model.Enums;
using Il2CppRonin.Model.Data;

namespace BornAgainM
{
    /// <summary>
    /// Personal DPS meter. Toggled with NumPad +, it records the damage the local player actually
    /// lands for a fixed window, then posts a summary to the game chat.
    ///
    /// Only effective hits count: the damage comes from the <c>HitBy</c> result of the entity hit
    /// (post-mitigation), not from the attacks fired. Enemies go through <c>WorldObject.HitBy</c>
    /// (Enemy.HitBy calls it); map objects such as the town training dummy go through
    /// <c>Environment.HitBy</c>, which does not call the base method, so both are hooked.
    /// </summary>
    internal class DpsMeter
    {
        private const float DPS_DURATION = 20f;
        private const int SEEN_CAP = 20000;

        private static bool isRecording;
        private static float startTime;
        private static uint localEntityId;
        private static string localName = "";
        private static readonly List<HitInfo> hits = new();

        // One hit per (attack, target): the Harmony postfix may run twice for one game call, and an
        // attack registers at most once on a given target.
        private static readonly HashSet<(ulong, IntPtr)> seen = new();

        /// <summary>One landed hit.</summary>
        private struct HitInfo
        {
            public int Damage;
            public bool IsTrueDamage;
            public bool IsCrit;
        }

        /// <summary>Per-frame: handle the NumPad + toggle and stop automatically after the window.</summary>
        public void Update()
        {
            if (Input.GetKeyDown(KeyCode.KeypadPlus))
            {
                if (!isRecording)
                    StartDPS();
                else
                    StopDPS();
            }

            if (isRecording && Time.time - startTime >= DPS_DURATION)
                StopDPS();
        }

        /// <summary>Start a DPS recording window, resolving the local player once up front.</summary>
        private void StartDPS()
        {
            var local = ResolveLocalPlayer();
            if (local == null)
            {
                MelonLogger.Msg("DPS Meter: local player not found");
                PostChat("DPS Meter: local player not found.");
                return;
            }

            try { localEntityId = (uint)local.EntityId; } catch { localEntityId = 0; }
            string nm = null;
            try { nm = local.EntityName; } catch { }
            if (string.IsNullOrEmpty(nm)) { try { nm = $"Player_{local.PlayerId}"; } catch { nm = "Player"; } }
            localName = nm;

            hits.Clear();
            seen.Clear();
            startTime = Time.time;
            isRecording = true;

            MelonLogger.Msg("=== DPS / COMBAT METER STARTED ===");
            PostChat("=== DPS STARTED for 20 Sec ===");
        }

        /// <summary>Resolve the local player: the authoritative controlled entity, falling back to
        /// the first Character in the scene if that is unavailable.</summary>
        private static Character ResolveLocalPlayer()
        {
            var world = World.Instance;
            Character c = null;
            if (world != null)
            {
                try { c = world.Entities?.Controlled?.TryCast<Character>(); } catch { }
            }
            if (c == null)
            {
                try { c = GameObject.FindObjectOfType<Character>(); } catch { }
            }
            return c;
        }

        /// <summary>Called by the HitBy postfixes: record a landed hit if it is the local player's.</summary>
        internal static void OnHit(WorldObject target, AttackView attack, int damage)
        {
            if (!isRecording || damage <= 0) return;
            try
            {
                if (target == null || target.Pointer == IntPtr.Zero) return;
                if (attack == null || attack.Pointer == IntPtr.Zero) return;
                var la = attack.LiveAttack;
                if (la == null || la.Pointer == IntPtr.Zero) return;
                if ((uint)la.OwnerId != localEntityId) return;   // only the local player's hits

                uint attackId = (uint)la._Id_k__BackingField;
                ulong attackKey = attackId != 0 ? attackId : (((ulong)(uint)la.OwnerId << 32) | (uint)la.StartTime);
                if (seen.Count > SEEN_CAP) seen.Clear();
                if (!seen.Add((attackKey, target.Pointer))) return;

                bool isTrue = false; try { isTrue = la.TrueDamage; } catch { }
                bool isCrit = false;
                try
                {
                    var flags = attack.Flags;
                    isCrit = (flags & AttackFlags.CriticalStrike) != 0;
                    isTrue = isTrue || (flags & AttackFlags.TrueDamage) != 0;
                }
                catch { }

                hits.Add(new HitInfo { Damage = damage, IsTrueDamage = isTrue, IsCrit = isCrit });
            }
            catch (Exception ex) { MelonLogger.Error($"[DpsMeter] {ex.Message}"); }
        }

        /// <summary>Stop recording and post the results to the game chat.</summary>
        private void StopDPS()
        {
            if (!isRecording) return;
            isRecording = false;

            // Window actually recorded (usually DPS_DURATION, but shorter if stopped early).
            float elapsed = Time.time - startTime;
            if (elapsed < 0.1f) elapsed = DPS_DURATION;

            if (hits.Count == 0)
            {
                PostChat("DPS Meter stopped: No hits landed.");
                MelonLogger.Msg("DPS Meter stopped: No hits landed.");
                return;
            }

            long total = hits.Sum(h => (long)h.Damage);
            double dps = total / elapsed;
            int crit = hits.Count(h => h.IsCrit);
            int trueCount = hits.Count(h => h.IsTrueDamage);
            int min = hits.Min(h => h.Damage);
            int max = hits.Max(h => h.Damage);
            double avg = hits.Average(h => h.Damage);

            PostChat($"=== DPS Meter Results ({elapsed:F0}s) ===");
            PostChat($"{localName} | DPS: {dps:F1} | Total: {total} dmg");
            PostChat($"Hits: {hits.Count} | Crit: {crit} | True: {trueCount} | Min: {min} | Max: {max} | Avg: {avg:F1}");

            hits.Clear();
            seen.Clear();
            MelonLogger.Msg("DPS Meter stopped - Results posted in game chat");
        }

        /// <summary>Post a message to the party chat.</summary>
        private void PostChat(string message)
        {
            try
            {
                var chatContainer = GameObject.FindObjectOfType<ChatContainer>();
                if (chatContainer == null) return;

                var chat = new Chat(
                    ChatType.PartyChat,
                    message,
                    BadgeType.None,
                    new Il2CppSystem.Nullable<int>(),
                    new Il2CppSystem.Nullable<ChatOwnerData>(),
                    new Il2CppSystem.Nullable<ChatIdData>(),
                    RankType.Admin,
                    (ushort)0
                );

                chatContainer.AddChat(chat);
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"Error in PostChat: {ex.Message}");
            }
        }
    }

    /// <summary>Landed hits on enemies and other world objects (Enemy.HitBy calls this base method).</summary>
    [HarmonyPatch(typeof(WorldObject), nameof(WorldObject.HitBy))]
    internal static class DpsWorldObjectHitPatch
    {
        static void Postfix(WorldObject __instance, AttackView attack, int __result)
            => DpsMeter.OnHit(__instance, attack, __result);
    }

    /// <summary>Landed hits on map objects such as the training dummy (does not call the base method).</summary>
    [HarmonyPatch(typeof(Il2Cpp.Environment), nameof(Il2Cpp.Environment.HitBy))]
    internal static class DpsEnvironmentHitPatch
    {
        static void Postfix(Il2Cpp.Environment __instance, AttackView attack, int __result)
            => DpsMeter.OnHit(__instance, attack, __result);
    }
}
