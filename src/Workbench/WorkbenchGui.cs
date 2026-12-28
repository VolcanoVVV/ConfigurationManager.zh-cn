using UnityEngine;

#if IL2CPP
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using Il2CppInterop.Runtime;
#endif

namespace ConfigurationManagerZhCn
{
    internal static class WorkbenchGui
    {
#if IL2CPP
        // Generated Unity proxies can expose methods whose native internal calls are absent.
        // Resolve once so IMGUI's Layout and Repaint passes take the same path.
        private static readonly bool CanFocusControl = HasInternalCall("UnityEngine.GUI::FocusControl");
        private static readonly bool CanNameControl = HasInternalCall("UnityEngine.GUI::SetNextControlName");
        private static readonly bool CanFocusWindow = HasInternalCall("UnityEngine.GUI::FocusWindow");
        private static readonly bool CanRaiseWindow = HasInternalCall("UnityEngine.GUI::BringWindowToFront");
        private static readonly bool CanSetDepth = HasInternalCall("UnityEngine.GUI::get_depth") && HasInternalCall("UnityEngine.GUI::set_depth");
        private static readonly bool CanGetTooltip = HasInternalCall("UnityEngine.GUI::Internal_GetTooltip");
        private static readonly bool CanClearTooltip = HasInternalCall("UnityEngine.GUI::Internal_SetTooltip");
        private static readonly bool CanResetInputAxes = HasInternalCall("UnityEngine.Input::ResetInputAxes");
        private static readonly bool CanSetImagePosition = HasInternalCall("UnityEngine.GUIStyle::set_imagePosition");
        internal static readonly bool CanDragWindow = HasInternalCall("UnityEngine.GUI::DragWindow_Injected");

        private static bool HasInternalCall(string signature) => IL2CPP.il2cpp_resolve_icall(signature) != IntPtr.Zero;
#endif

        internal static void FocusControl(string name)
        {
#if IL2CPP
            if (!CanFocusControl || (name != null && !CanNameControl)) return;
#endif
            GUI.FocusControl(name);
        }

        internal static void SetNextControlName(string name)
        {
#if IL2CPP
            if (!CanNameControl || !CanFocusControl) return;
#endif
            GUI.SetNextControlName(name);
        }

        internal static void BringWindowToFront(int id)
        {
#if IL2CPP
            if (!CanRaiseWindow) return;
#endif
            GUI.BringWindowToFront(id);
        }

        internal static int GetDepth()
        {
#if IL2CPP
            if (!CanSetDepth) return 0;
#endif
            return GUI.depth;
        }

        internal static void SetDepth(int depth)
        {
#if IL2CPP
            if (!CanSetDepth) return;
#endif
            GUI.depth = depth;
        }

        internal static string GetTooltip()
        {
#if IL2CPP
            if (!CanGetTooltip) return string.Empty;
#endif
            return GUI.tooltip;
        }

        internal static void ClearTooltip()
        {
#if IL2CPP
            if (!CanClearTooltip) return;
#endif
            GUI.tooltip = string.Empty;
        }

        internal static void ResetInputAxes()
        {
#if IL2CPP
            if (!CanResetInputAxes) return;
#endif
            Input.ResetInputAxes();
        }

        internal static void SetImageLeft(GUIStyle style)
        {
#if IL2CPP
            if (!CanSetImagePosition) return;
#endif
            style.imagePosition = ImagePosition.ImageLeft;
        }

        internal static Rect LastLayoutRect()
        {
            var current = Event.current;
            if (current == null || current.type == EventType.Layout || current.type == EventType.Used)
                return default(Rect);
#if IL2CPP
            // GetLast logs an error during Repaint if this layout group has not drawn a control.
            var group = GUILayoutUtility.current?.topLevel;
            if (group == null) return default(Rect);
            var cursor = group.m_Cursor;
            if (cursor <= 0 || cursor > (group.entries?.Count ?? 0)) return default(Rect);
#endif
            return GUILayoutUtility.GetLastRect();
        }

#if IL2CPP
        internal static void FocusWindow(int id)
        {
            if (CanFocusWindow) GUI.FocusWindow(id);
        }

        internal static void ResetManagerInputAxes(IInputSystem input)
        {
            if (CanResetInputAxes) input.ResetInputAxes();
        }
#endif
    }

#if IL2CPP
    [HarmonyPatch]
    internal static class ConfigurationManagerGuiCompatibilityPatch
    {
        private static readonly Dictionary<MethodInfo, MethodInfo> Replacements = new Dictionary<MethodInfo, MethodInfo>
        {
            { AccessTools.Method(typeof(IInputSystem), nameof(IInputSystem.ResetInputAxes)), AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.ResetManagerInputAxes)) },
            { AccessTools.Method(typeof(GUI), nameof(GUI.SetNextControlName)), AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.SetNextControlName)) },
            { AccessTools.Method(typeof(GUI), nameof(GUI.FocusControl)), AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.FocusControl)) },
            { AccessTools.Method(typeof(GUI), nameof(GUI.FocusWindow)), AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.FocusWindow)) },
            { AccessTools.PropertyGetter(typeof(GUI), nameof(GUI.tooltip)), AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.GetTooltip)) },
            { AccessTools.Method(typeof(GUI), nameof(GUI.DragWindow), Type.EmptyTypes),
                AccessTools.Method(typeof(ConfigurationManagerWindowDrag), nameof(ConfigurationManagerWindowDrag.HandleWindow)) }
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "OnGUI", "SettingsWindow", "DrawWindowHeader", "DrawTooltip" })
            {
                var method = ConfigurationManagerMethods.Get("ConfigurationManager", name);
                if (method != null) yield return method;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase originalMethod)
        {
            foreach (var instruction in instructions)
            {
                var called = instruction.operand as MethodInfo;
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) &&
                    called != null && Replacements.TryGetValue(called, out var replacement))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                if (originalMethod.Name == "SettingsWindow" && called?.DeclaringType == typeof(GUILayoutUtility) &&
                    called.Name == nameof(GUILayoutUtility.GetLastRect))
                    instruction.operand = AccessTools.Method(typeof(WorkbenchGui), nameof(WorkbenchGui.LastLayoutRect));
                yield return instruction;
                if (originalMethod.Name == "OnGUI" && called?.DeclaringType == typeof(GUILayout) &&
                    called.Name == nameof(GUILayout.Window) && called.ReturnType == typeof(Rect))
                {
                    // Feed the position into the manager's own comparison and moved-window flags.
                    yield return CodeInstruction.Call(typeof(ConfigurationManagerWindowDrag), nameof(ConfigurationManagerWindowDrag.ApplyPosition));
                }
            }
        }
    }
#endif
}
