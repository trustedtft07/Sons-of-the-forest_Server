using Assemblies.Sons.Cinematics;
using HarmonyLib;
using Sons.Animation;
using Sons.Cutscenes;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Multiplayer;
using Sons.Player.Stats;
using TheForest.Items.Inventory;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;

namespace FastDeathRespawn;

internal static class DeathRespawnPatches
{
    private static bool _hasSavedDeathState;
    private static bool _hasDeathTransform;
    private static Vector3 _savedDeathPos;
    private static Quaternion _savedDeathRot;
    private static bool _savedWasUnderwater;
    private static ItemInstance _savedRightInstance;
    private static ItemInstance _savedLeftInstance;
    private static int _savedRightItemId = -1;
    private static int _savedLeftItemId = -1;

    internal static void ClearSavedDeathState()
    {
        _hasSavedDeathState = false;
        _hasDeathTransform = false;
        _savedWasUnderwater = false;
        _savedRightInstance = null;
        _savedLeftInstance = null;
        _savedRightItemId = -1;
        _savedLeftItemId = -1;
    }

    private static void CaptureDeathState(DeathType deathType)
    {
        if (_hasSavedDeathState) return;

        var tr = LocalPlayer.Transform;
        if (tr != null)
        {
            _savedDeathPos = tr.position;
            _savedDeathRot = tr.rotation;
            _hasDeathTransform = true;
        }
        else
        {
            _hasDeathTransform = false;
        }

        _savedWasUnderwater = LocalPlayer.IsUnderwater || deathType == DeathType.Drowning;

        var inv = LocalPlayer.Inventory;
        if (inv != null)
        {
            _savedRightInstance = inv.RightHandItem;
            _savedLeftInstance = inv.LeftHandItem;
            _savedRightItemId = _savedRightInstance != null ? _savedRightInstance._itemID : -1;
            _savedLeftItemId = _savedLeftInstance != null ? _savedLeftInstance._itemID : -1;
        }

        _hasSavedDeathState = true;
    }

    private static Vector3 ResolveSafeRespawnPosition(Vector3 origin)
    {
        var playerRoot = LocalPlayer.Transform;
        var hits = Physics.RaycastAll(origin + Vector3.up * 1.2f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
            return origin;

        float bestY = float.NegativeInfinity;
        float maxAllowedY = origin.y + 0.5f;

        for (int i = 0; i < hits.Length; i++)
        {
            var col = hits[i].collider;
            if (col == null) continue;
            if (playerRoot != null && col.transform.IsChildOf(playerRoot)) continue;

            float y = hits[i].point.y;
            if (y <= maxAllowedY && y > bestY)
                bestY = y;
        }

        return bestY > float.NegativeInfinity
            ? new Vector3(origin.x, bestY + 0.05f, origin.z)
            : origin;
    }

    private static void TeleportToSavedDeathSpot()
    {
        if (!Config.RespawnNearDeath.Value || !_hasSavedDeathState || !_hasDeathTransform || _savedWasUnderwater)
            return;

        var tr = LocalPlayer.Transform;
        if (tr == null) return;

        tr.SetPositionAndRotation(ResolveSafeRespawnPosition(_savedDeathPos), _savedDeathRot);

        var fp = LocalPlayer.FpCharacter;
        if (fp != null)
        {
            fp.ClearRigidbodyVelocity();
            fp.ForceAboveTerrainIfClipping();
        }
    }

    private static void HideRetrieveInventoryTutorial()
    {
        if (!Config.KeepInventoryOnDeath.Value || !HudGui.HasInstance) return;

        var tutorials = HudGui.Tutorials;
        if (tutorials != null && tutorials._retrieveInventoryTutorial != null)
            tutorials.ShowTutorial(tutorials._retrieveInventoryTutorial, false, 0f, false);
    }

    private static void TryEquipSavedSlot(PlayerInventory inv, ItemInstance instance, int itemId, EquipmentSlot slot)
    {
        if (itemId <= 0 || !inv.Owns(itemId)) return;

        if (instance != null &&
            inv.TryEquip(instance, false, false, new Il2CppSystem.Nullable<EquipmentSlot>(slot), false, false))
            return;

        inv.TryEquip(itemId, false, false, false);
    }

    private static void RestoreHeldItems()
    {
        if (!Config.KeepHeldItemsOnDeath.Value || !_hasSavedDeathState) return;

        var inv = LocalPlayer.Inventory;
        if (inv == null || LocalPlayer.IsUnderwater) return;
        if (LocalPlayer.AnimControl != null && LocalPlayer.AnimControl.IsSwimming) return;

        // Match FinalizeResetFromHeal order: left hand first, then right hand (so 2H weapons cleanly override).
        TryEquipSavedSlot(inv, _savedLeftInstance, _savedLeftItemId, EquipmentSlot.LeftHand);
        TryEquipSavedSlot(inv, _savedRightInstance, _savedRightItemId, EquipmentSlot.RightHand);
    }
    private static void ClearFadeToBlack()
    {
        var playerTransform = LocalPlayer.Transform;
        if (playerTransform == null) return;

        var fade = playerTransform.GetComponentInChildren<FadeToBlack>();
        if (fade != null)
            fade.ForceClear();
    }

    private static void ClearWaitForSeconds(ref Il2CppSystem.Object current)
    {
        if (current != null && current.TryCast<WaitForSeconds>() != null)
            current = null;
    }

    private static void DisableStageColliders(GameObject stage)
    {
        if (stage == null) return;

        var colliders = stage.GetComponentsInChildren<Collider>(true);
        if (colliders == null) return;

        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = false;
        }
    }

    private static void EnsureLocalPlayerUnlocked()
    {
        ClearFadeToBlack();

        var cam = LocalPlayer.CamFollowHead;
        if (cam != null && (cam.followAnim || cam.smoothLock))
            cam.RevertToUnlockedState();

        var fp = LocalPlayer.FpCharacter;
        if (fp != null)
            fp.ForceAboveTerrainIfClipping();
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.DoBasicDeath))]
    private static class DoBasicDeathPatch
    {
        private static bool Prefix(PlayerStats __instance, bool respawnPrompt)
        {
            if (!Config.SkipDeathAnim.Value) return true;

            // Fire control lock immediately instead of waiting on the delayed Invoke from StartDeathRoutine,
            // so it cannot trigger late after an instant revive or respawn.
            __instance.CancelInvoke(nameof(PlayerStats.resetInjuredBool));
            __instance.CancelInvoke(nameof(PlayerStats.disablePlayerControl));

            if (!BoltNetwork.isRunning)
            {
                if (__instance._animator != null)
                    __instance._animator.SetBool(AnimationHashes.deathBoolHash, true);
            }
            else
            {
                __instance.resetInjuredBool();
                __instance.disablePlayerControl();
            }

            __instance.CheckFirstDeathOption(respawnPrompt);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.CheckFirstDeathOption))]
    private static class CheckFirstDeathOptionPatch
    {
        private static bool Prefix(PlayerStats __instance, bool respawnPrompt)
        {
            if (!Config.SkipDeathAnim.Value) return true;

            __instance._playerDeathCount++;

            if (!BoltNetwork.isRunning)
            {
                __instance.FirstDeathRoutine();
                return false;
            }

            bool quickNetwork = !respawnPrompt || Config.SkipMpDownedWait.Value;
            __instance.KillPlayerWithRespawnPrompt(quickNetwork);
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.StartDeathRoutine))]
    private static class StartDeathRoutinePatch
    {
        private static void Prefix(DeathType deathType)
        {
            CaptureDeathState(deathType);
        }

        private static void Postfix(PlayerStats __instance)
        {
            if (!Config.SkipDeathAnim.Value) return;

            bool fireSwim = __instance.IsInvoking(nameof(PlayerStats.EndSwimmingDeathRoutine));
            bool fireEnd = __instance.IsInvoking(nameof(PlayerStats.EndDeathRoutine));

            if (fireSwim || fireEnd)
            {
                bool hadInjured = __instance.IsInvoking(nameof(PlayerStats.resetInjuredBool));
                bool hadControl = __instance.IsInvoking(nameof(PlayerStats.disablePlayerControl));
                __instance.CancelInvoke(nameof(PlayerStats.resetInjuredBool));
                __instance.CancelInvoke(nameof(PlayerStats.disablePlayerControl));

                if (BoltNetwork.isRunning)
                {
                    if (hadInjured) __instance.resetInjuredBool();
                    if (hadControl) __instance.disablePlayerControl();
                }
            }

            if (fireSwim)
            {
                __instance.CancelInvoke(nameof(PlayerStats.EndSwimmingDeathRoutine));
                __instance.EndSwimmingDeathRoutine();
            }

            if (fireEnd)
            {
                __instance.CancelInvoke(nameof(PlayerStats.EndDeathRoutine));
                __instance.EndDeathRoutine();
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.EndDeathRoutine))]
    private static class EndDeathRoutinePatch
    {
        private static void Postfix(PlayerStats __instance)
        {
            if (!Config.SkipDeathAnim.Value) return;

            if (__instance.IsInvoking(nameof(PlayerStats.KillPlayer)))
            {
                __instance.CancelInvoke(nameof(PlayerStats.KillPlayer));
                __instance.KillPlayerWithRespawnPrompt(Config.SkipMpDownedWait.Value);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.EndSwimmingDeathRoutine))]
    private static class EndSwimmingDeathRoutinePatch
    {
        private static void Postfix(PlayerStats __instance)
        {
            if (!Config.SkipDeathAnim.Value) return;

            if (__instance.IsInvoking(nameof(PlayerStats.KillPlayer)))
            {
                __instance.CancelInvoke(nameof(PlayerStats.KillPlayer));
                __instance.KillPlayerWithRespawnPrompt(Config.SkipMpDownedWait.Value);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerStats._MultiplayerRespawnWorker_d__260), nameof(PlayerStats._MultiplayerRespawnWorker_d__260.MoveNext))]
    private static class MultiplayerRespawnWorkerPatch
    {
        private static void Postfix(PlayerStats._MultiplayerRespawnWorker_d__260 __instance, bool __result)
        {
            if (!Config.SkipDeathAnim.Value || !__result) return;

            // Keep every state transition in MultiplayerRespawnWorker intact, only skip the animation wait yields.
            __instance.__2__current = null;
            if (Config.SkipWakeupAnim.Value)
                ClearFadeToBlack();
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.HealedMp))]
    private static class HealedMpPatch
    {
        private static void Prefix(PlayerStats __instance, ref bool instant)
        {
            __instance.CancelInvoke(nameof(PlayerStats.resetInjuredBool));
            __instance.CancelInvoke(nameof(PlayerStats.disablePlayerControl));

            if (Config.SkipReviveAnim.Value)
                instant = true;
        }

        private static void Postfix()
        {
            ClearSavedDeathState();
            if (!Config.SkipReviveAnim.Value) return;

            ClearFadeToBlack();
            var cam = LocalPlayer.CamFollowHead;
            if (cam != null && cam.followAnim)
                cam.RevertToUnlockedState();
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.FinalizeKillPlayer))]
    private static class FinalizeKillPlayerPatch
    {
        private static void Postfix()
        {
            ClearSavedDeathState();
        }
    }

    [HarmonyPatch(typeof(MultiplayerRespawnTimer), nameof(MultiplayerRespawnTimer.Update))]
    private static class MultiplayerRespawnTimerPatch
    {
        private static bool Prefix(MultiplayerRespawnTimer __instance)
        {
            if (!Config.SkipMpDownedWait.Value || __instance.OnRespawn == null) return true;

            __instance.DoRespawn();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase._InitializeLocalPlayer_d__79), nameof(PlayerDeathCutsceneBase._InitializeLocalPlayer_d__79.MoveNext))]
    private static class InitializeLocalPlayerPatch
    {
        private static void Postfix(PlayerDeathCutsceneBase._InitializeLocalPlayer_d__79 __instance, bool __result)
        {
            if (!Config.SkipWakeupAnim.Value || !__result) return;
            if (__instance.__4__this == null || __instance.__4__this.IsCoopPlayerProxy) return;

            // Only replace WaitForSeconds yields; keep WaitForFixedUpdate so physics and transforms stay synced.
            var cur = __instance.__2__current;
            ClearWaitForSeconds(ref cur);
            __instance.__2__current = cur;
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase._LocalPlayerWorker_d__83), nameof(PlayerDeathCutsceneBase._LocalPlayerWorker_d__83.MoveNext))]
    private static class LocalPlayerWorkerPatch
    {
        private static void Postfix(PlayerDeathCutsceneBase._LocalPlayerWorker_d__83 __instance, bool __result)
        {
            if (!Config.SkipWakeupAnim.Value || !__result) return;
            if (__instance.__4__this == null || __instance.__4__this.IsCoopPlayerProxy) return;

            var cur = __instance.__2__current;
            ClearWaitForSeconds(ref cur);
            __instance.__2__current = cur;
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase._WaitForIntroOrIdle_d__37), nameof(PlayerDeathCutsceneBase._WaitForIntroOrIdle_d__37.MoveNext))]
    private static class WaitForIntroOrIdlePatch
    {
        private static bool Prefix(PlayerDeathCutsceneBase._WaitForIntroOrIdle_d__37 __instance, ref bool __result)
        {
            if (!Config.SkipWakeupAnim.Value) return true;
            if (__instance.__4__this == null || __instance.__4__this.IsCoopPlayerProxy) return true;

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase._SetupLocalPlayerProps_d__81), nameof(PlayerDeathCutsceneBase._SetupLocalPlayerProps_d__81.MoveNext))]
    private static class SetupLocalPlayerPropsPatch
    {
        private static void Postfix(PlayerDeathCutsceneBase._SetupLocalPlayerProps_d__81 __instance, bool __result)
        {
            if (__instance.__4__this == null || __instance.__4__this.IsCoopPlayerProxy) return;

            if (__result)
            {
                TeleportToSavedDeathSpot();

                if (Config.SkipWakeupAnim.Value)
                {
                    var cur = __instance.__2__current;
                    ClearWaitForSeconds(ref cur);
                    __instance.__2__current = cur;
                }
            }
            else if (Config.SkipWakeupAnim.Value)
            {
                ClearFadeToBlack();
            }
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84), nameof(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84.MoveNext))]
    private static class DoLocalPlayerOutroPhasePatch
    {
        private static bool Prefix(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84 __instance, ref bool __result)
        {
            if (__instance.__1__state != 3) return true;
            if (!Config.KeepInventoryOnDeath.Value || !Config.KeepHeldItemsOnDeath.Value) return true;

            var cutscene = __instance.__4__this;
            if (cutscene == null || cutscene.IsCoopPlayerProxy) return true;

            // Skip vanilla's forced combat-knife equip so CleanupInternal can restore pre-death held items.
            __instance.__1__state = -1;
            __result = false;
            return false;
        }

        private static void Postfix(PlayerDeathCutsceneBase._DoLocalPlayerOutroPhase_d__84 __instance, bool __result)
        {
            if (!__result) return;

            var cutscene = __instance.__4__this;
            if (cutscene == null || cutscene.IsCoopPlayerProxy) return;

            // State 1 waits for the player to hold/press E to cut the rope or break free.
            if (__instance.__1__state == 1 && !__instance._breakout_5__2 &&
                (Config.AutoCutRope.Value || Config.SkipWakeupAnim.Value))
            {
                __instance._breakout_5__2 = true;

                var anim = __instance.__8__1 != null ? __instance.__8__1.animator : __instance.animator;
                if (anim != null)
                    anim.SetInteger(cutscene._cutsceneStageHash, 1);

                if (cutscene._breakoutPrompt != null)
                    cutscene._breakoutPrompt.SetActive(false);

                var trigger = __instance._cutSceneTrigger_5__3;
                if (trigger != null && trigger._eventTriggered != null)
                    trigger._eventTriggered.Invoke();
            }

            if (!Config.SkipWakeupAnim.Value) return;

            // State 2 waits for Outro anim start; State 3 waits for DoWaitForOutroAnimFinish.
            if (__instance.__1__state == 2 || __instance.__1__state == 3)
                __instance.__2__current = null;
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase), nameof(PlayerDeathCutsceneBase.CleanupLocalPlayer))]
    private static class CleanupLocalPlayerPatch
    {
        private static void Postfix(PlayerDeathCutsceneBase __instance)
        {
            if (__instance.IsCoopPlayerProxy) return;

            if (Config.SkipWakeupAnim.Value)
            {
                // Prevent the player from colliding with the effigy pole / stage prop during its 0.5s cleanup timer.
                DisableStageColliders(__instance._cutsceneStageGameObject);
                EnsureLocalPlayerUnlocked();
            }
        }
    }

    [HarmonyPatch(typeof(PlayerDeathCutsceneBase), nameof(PlayerDeathCutsceneBase.CleanupInternal))]
    private static class CleanupInternalPatch
    {
        private static void Postfix(PlayerDeathCutsceneBase __instance)
        {
            if (__instance.IsCoopPlayerProxy) return;

            TeleportToSavedDeathSpot();
            HideRetrieveInventoryTutorial();
            RestoreHeldItems();
            ClearSavedDeathState();
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction._InitializePlayer_d__19), nameof(PlayerWakeInCoffinAction._InitializePlayer_d__19.MoveNext))]
    private static class CoffinInitPatch
    {
        private static void Postfix(PlayerWakeInCoffinAction._InitializePlayer_d__19 __instance, bool __result)
        {
            if (!Config.SkipWakeupAnim.Value || !__result) return;

            var cur = __instance.__2__current;
            ClearWaitForSeconds(ref cur);
            __instance.__2__current = cur;
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction._SetupCoffin_d__18), nameof(PlayerWakeInCoffinAction._SetupCoffin_d__18.MoveNext))]
    private static class CoffinSetupPatch
    {
        private static void Postfix(PlayerWakeInCoffinAction._SetupCoffin_d__18 __instance, bool __result)
        {
            if (__result)
            {
                TeleportToSavedDeathSpot();

                if (Config.SkipWakeupAnim.Value)
                {
                    var cur = __instance.__2__current;
                    ClearWaitForSeconds(ref cur);
                    __instance.__2__current = cur;
                }
            }
            else if (Config.SkipWakeupAnim.Value)
            {
                ClearFadeToBlack();
            }
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction._Worker_d__14), nameof(PlayerWakeInCoffinAction._Worker_d__14.MoveNext))]
    private static class CoffinWorkerPatch
    {
        private static void Postfix(PlayerWakeInCoffinAction._Worker_d__14 __instance, bool __result)
        {
            if (!Config.SkipWakeupAnim.Value || !__result) return;

            var cur = __instance.__2__current;
            ClearWaitForSeconds(ref cur);
            __instance.__2__current = cur;
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction._DoLighterStage_d__16), nameof(PlayerWakeInCoffinAction._DoLighterStage_d__16.MoveNext))]
    private static class CoffinLighterStagePatch
    {
        private static bool Prefix(PlayerWakeInCoffinAction._DoLighterStage_d__16 __instance, ref bool __result)
        {
            if (!Config.SkipWakeupAnim.Value && !Config.AutoCutRope.Value) return true;

            if (__instance.__4__this != null && __instance.__4__this._lighterPrompt != null)
                __instance.__4__this._lighterPrompt.SetActive(false);

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction._DoOutroStage_d__15), nameof(PlayerWakeInCoffinAction._DoOutroStage_d__15.MoveNext))]
    private static class CoffinOutroStagePatch
    {
        private static bool Prefix(PlayerWakeInCoffinAction._DoOutroStage_d__15 __instance, ref bool __result)
        {
            if (!Config.SkipWakeupAnim.Value) return true;

            var coffin = __instance.__4__this;
            if (coffin != null)
            {
                if (coffin._breakoutPrompt != null)
                    coffin._breakoutPrompt.SetActive(false);
                if (coffin.HeldLighterGo != null)
                    coffin.HeldLighterGo.SetActive(false);
                if (coffin.HeldLighterFlame != null)
                    coffin.HeldLighterFlame.SetActive(false);
            }

            if (LocalPlayer.Animator != null)
                LocalPlayer.Animator.SetInteger(AnimationHashes.cutSceneStageHash, 0);

            __result = false;
            return false;
        }

        private static void Postfix(PlayerWakeInCoffinAction._DoOutroStage_d__15 __instance, bool __result)
        {
            if (!__result || !Config.AutoCutRope.Value || Config.SkipWakeupAnim.Value) return;

            if (__instance.__1__state == 1 && !__instance._breakout_5__3)
            {
                __instance._breakout_5__3 = true;
                if (LocalPlayer.Animator != null)
                    LocalPlayer.Animator.SetInteger(AnimationHashes.cutSceneStageHash, 2);
                if (__instance.__4__this != null && __instance.__4__this._breakoutPrompt != null)
                    __instance.__4__this._breakoutPrompt.SetActive(false);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerWakeInCoffinAction), nameof(PlayerWakeInCoffinAction.Cleanup))]
    private static class CoffinCleanupPatch
    {
        private static void Postfix(PlayerWakeInCoffinAction __instance)
        {
            if (Config.SkipWakeupAnim.Value)
            {
                DisableStageColliders(__instance._coffinGameObject);
                EnsureLocalPlayerUnlocked();
            }

            TeleportToSavedDeathSpot();
            HideRetrieveInventoryTutorial();
            RestoreHeldItems();
            ClearSavedDeathState();
        }
    }

    [HarmonyPatch(typeof(PlayerWakeUpOnBeachAction._StartAndWaitForState_d__1), nameof(PlayerWakeUpOnBeachAction._StartAndWaitForState_d__1.MoveNext))]
    private static class BeachWakeupPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!Config.SkipWakeupAnim.Value) return true;

            ClearFadeToBlack();
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerWakeUpOnBeachAction._WakeUpOnBeachRoutine_d__0), nameof(PlayerWakeUpOnBeachAction._WakeUpOnBeachRoutine_d__0.MoveNext))]
    private static class BeachWakeupRoutinePatch
    {
        private static void Postfix(bool __result)
        {
            if (__result) return;

            RestoreHeldItems();
            ClearSavedDeathState();
        }
    }

    [HarmonyPatch(typeof(PlayerRetrieveDroppedInventoryAction), nameof(PlayerRetrieveDroppedInventoryAction.SpawnAndFillDroppedInventoryBag),
        new[] { typeof(Vector3), typeof(Vector3) })]
    private static class SpawnDroppedBagPatch
    {
        private static bool Prefix(PlayerRetrieveDroppedInventoryAction __instance, ref DroppedInventoryItemsPickup __result)
        {
            if (!Config.KeepInventoryOnDeath.Value || __instance._loadInventoryFromSave) return true;

            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(DroppedInventoryItemsPickup), nameof(DroppedInventoryItemsPickup.RetrieveInventory))]
    private static class DroppedBagRetrievePatch
    {
        private static void Prefix(DroppedInventoryItemsPickup __instance)
        {
            if (Config.SkipBagPickupAnim.Value)
                __instance._skipAnimation = true;
        }
    }

    [HarmonyPatch(typeof(PlayerRetrieveDroppedInventoryAction), nameof(PlayerRetrieveDroppedInventoryAction.StartRetrieval))]
    private static class StartBagRetrievalPatch
    {
        private static void Prefix(ref bool skipAnimation)
        {
            if (Config.SkipBagPickupAnim.Value)
                skipAnimation = true;
        }
    }
}
