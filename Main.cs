using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using System.Collections.Generic;
using System.IO;
using System;
using Il2CppInterop.Runtime.Injection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Lethe.Patches;
using System.Reflection;
using Motions;
using UnityEngine;
using UnityEngine.UI;
using Unity.Collections;
using JoyfulDefense;
using BattleUI;
using TMPro;
using BattleUI.Abnormality;
using ModularSkillScripts.Patches;
using BattleUI.Operation;
using UnityEngine.EventSystems;

namespace JoyfulDefense;

[BepInPlugin(GUID, NAME, VERSION)]
[BepInDependency("Lethe")]
public class JoyfulDefense : BasePlugin
{
    public const string GUID = $"{AUTHOR}.{NAME}";
    public const string NAME = "JoyfulDefense";
    public const string VERSION = "1.1.2";
    public const string AUTHOR = "MT";

    public static JoyfulDefense Instance;
    public static ManualLogSource Logger;
    public static readonly Il2CppSystem.Collections.Generic.Dictionary<SinActionModel, bool> joyfulDict = new();
    public static readonly Il2CppSystem.Collections.Generic.Dictionary<SinActionModel, UnitSinModel> joyfulDefense = new();

    public override void Load()
    {
        Instance = this;
        Logger = Log;

        Harmony harmony = new Harmony(NAME);
        harmony.PatchAll(typeof(JoyfulPatches));

        Logger.LogMessage("So joyful!");
    }

    public static void JoyfulDefensePush(NewOperationPortraitSlot opSlot)
    {
        SinActionModel sam = opSlot?._sinActionSlot?._sinAction;
        if (sam == null) return;
        Il2CppSystem.Collections.Generic.List<UnitSinModel> currentSinList = sam.currentSinList;
        Il2CppSystem.Collections.Generic.List<UnitSinModel> readySinList = sam.readySinList;
        if (currentSinList == null) return;

        if (!joyfulDict.TryGetValue(sam, out _)) joyfulDict[sam] = false;
        joyfulDict.TryGetValue(sam, out bool isJoyful);

        if (!isJoyful)
        {
            if (currentSinList[0].SinOption == SIN_OPTION.Defense)
            {
                Logger.LogFatal("Already def skill");
                return;
            }
            int defId = sam._unitModel.GetDefaultDefenseSkillID(sam.GetSlotIndex());
            UnitSinModel unitSin = new UnitSinModel(defId, sam._unitModel, sam);
            UnitSinModel topSin = currentSinList[1];
            currentSinList.RemoveAt(1);
            currentSinList.Insert(0, unitSin);
            readySinList.Insert(0, sam.readySin);
            sam.readySin = topSin;
            joyfulDict[sam] = true;
            joyfulDefense[sam] = unitSin;
        }
        else
        {
            if (currentSinList[0].SinOption != SIN_OPTION.Defense)
            {
                Logger.LogFatal("Not a def skill");
                return;
            }
            currentSinList.RemoveAt(0);
            currentSinList.Add(sam.readySin);
            if (readySinList._size == 0) readySinList.Add(sam.DequeueSin());
            UnitSinModel nextSin = readySinList[0];
            sam.readySin = nextSin;
            readySinList.RemoveAt(0);
            joyfulDict[sam] = false;
        }

        var controller = SingletonBehavior<BattleUIRoot>.Instance.NewOperationController;

        if (controller != null)
        {
            NewOperationSinActionSlot newOperationSinActionSlot = null;

            foreach (NewOperationSinActionSlot slot in controller._sinActionSlotList)
            {
                if (slot?.SinAction?.Pointer == sam.Pointer && slot.SinAction != null)
                {
                    newOperationSinActionSlot = slot;
                    break;
                }
            }

            if (newOperationSinActionSlot != null)
            {
                if (currentSinList.Count > 2) newOperationSinActionSlot._readySinSlot.SetData(currentSinList[2]); else newOperationSinActionSlot._readySinSlot.SetData(sam.readySin);
                if (currentSinList.Count > 1) newOperationSinActionSlot._secondSinSlot.SetData(currentSinList[1]);
                newOperationSinActionSlot._firstSinSlot.SetData(currentSinList[0]);
            }
            controller.UpdateAllSlotForNormal();
        }
    }


    internal static class JoyfulPatches
    {
        [HarmonyPatch(typeof(NewOperationPortraitSlot), nameof(NewOperationPortraitSlot.OnPointerDown))]
        [HarmonyPrefix]
        public static void Joyful_Portrait_PointerDown(NewOperationPortraitSlot __instance, PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                try
                {
                    JoyfulDefensePush(__instance);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Failed to push in defense skill: {ex}");
                }
            }
        }

        [HarmonyPatch(typeof(NewOperationController), nameof(NewOperationController.EquipDefense))]
        [HarmonyPrefix]
        [HarmonyBefore(["GlitchGames.ModularSkillScripts"])]
        public static bool Joyful_NewOperationController_EquipDefense(bool equiped, SinActionModel sinAction, NewOperationController __instance)
        {
            if (!joyfulDict.TryGetValue(sinAction, out _)) joyfulDict[sinAction] = false;
            if (joyfulDict[sinAction]) return false;
            return true;
        }

        [HarmonyPatch(typeof(StageModel), nameof(StageModel.Init))]
        [HarmonyPrefix]
        public static void Joyful_StageModel_Init(StageModel __instance)
        {
            joyfulDict.Clear();
            joyfulDefense.Clear();
        }

        [HarmonyPatch(typeof(StageModel), nameof(StageModel.OnStageEnd))]
        [HarmonyPrefix]
        public static void Joyful_StageModel_OnStageEnd(StageModel __instance)
        {
            joyfulDict.Clear();
            joyfulDefense.Clear();
        }

        [HarmonyPatch(typeof(NewOperationController), nameof(NewOperationController.SetData))]
        [HarmonyPostfix]
        public static void Joyful_NewOperationController_SetData(NewOperationController __instance, Il2CppSystem.Collections.Generic.List<SinActionModel> sinActionList, bool isRoundStart)
        {
            if (sinActionList == null) return;
            foreach (SinActionModel sam in sinActionList)
            {
                if (!sam.currentSinList[0].GetSkill().IsDefense()) joyfulDict[sam] = false;
            }
        }

        [HarmonyPatch(typeof(SinActionModel_Player), nameof(SinActionModel_Player.EquipEgoSin))]
        [HarmonyPrefix]
        public static void Joyful_SinActionModel_EquipEgoSin(BattleEgoModel ego, bool isOverClock, bool isErodeSkill, SinActionModel_Player __instance)
        {
            // if (joyfulDict.TryGetValue(__instance, out bool isJoyful)) if (isJoyful) egofulDict[__instance] = true;
            // return true;
        }

        [HarmonyPatch(typeof(SinActionModel), nameof(SinActionModel.UnEquipEgoSinAndReturnOriginSin))]
        [HarmonyPrefix]
        public static void Joyful_SinActionModel_UnEquipEgoSinAndReturnOriginSin(BattleEgoModel ego, bool isReturn, bool needReselect, SinActionModel __instance)
        {
            if (joyfulDict.TryGetValue(__instance, out bool isJoyful) && isJoyful && joyfulDefense.TryGetValue(__instance, out UnitSinModel pushedInDef)) ego._originSin = pushedInDef;
        }
    }
}
