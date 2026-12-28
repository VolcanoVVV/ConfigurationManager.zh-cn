using BepInEx;
using UnityEngine;

namespace ConfigurationManagerZhCn
{
    internal static class ConfigurationManagerWindowDrag
    {
        private static bool _dragging;
        private static Vector2 _lastPointer;
        private static Vector2 _pendingOffset;

        // Called after the native window's controls have had a chance to handle the press.
        internal static void HandleWindow()
        {
            if (WorkbenchGui.CanDragWindow)
            {
                GUI.DragWindow();
                return;
            }

            var current = Event.current;
            if (current.type != EventType.MouseDown || current.button != 0 || !GUI.enabled || GUIUtility.hotControl != 0)
                return;
            _lastPointer = PointerPosition();
            _dragging = true;
            current.Use();
        }

        // Track the drag at the root, where coordinates stay stable as the window moves.
        internal static void BeginFrame(bool windowVisible)
        {
            _pendingOffset = default(Vector2);
            if (!_dragging) return;
            var current = Event.current;
            if (!windowVisible || current == null || !Application.isFocused || current.rawType == EventType.MouseLeaveWindow)
            {
                _dragging = false;
                return;
            }

            if (current.button != 0) return;
            if (current.rawType == EventType.MouseUp)
            {
                _dragging = false;
                if (current.type == EventType.MouseUp) current.Use();
            }
            else if (current.rawType == EventType.MouseDrag)
            {
                var pointer = PointerPosition();
                _pendingOffset = pointer - _lastPointer;
                _lastPointer = pointer;
                if (current.type == EventType.MouseDrag) current.Use();
            }
        }

        internal static Rect ApplyPosition(Rect window)
        {
            if (_pendingOffset == Vector2.zero) return window;
            window.x = Mathf.Clamp(window.x + _pendingOffset.x, 0f, Mathf.Max(0f, ConfigurationManagerScale.Width - window.width));
            window.y = Mathf.Clamp(window.y + _pendingOffset.y, 0f, Mathf.Max(0f, ConfigurationManagerScale.Height - window.height));
            return window;
        }

        private static Vector2 PointerPosition()
        {
            var mouse = ConfigurationManagerScale.ScaleMouse(UnityInput.Current.mousePosition);
            return new Vector2(mouse.x, ConfigurationManagerScale.Height - mouse.y);
        }
    }
}
