// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d (MediaProduction)
// Purpose: Temporary utility EditorWindow hosting any real Unity Inspector for offscreen GrabPixels capture.

using UnityEditor;
using UnityEngine;

namespace PlatformNavigation2D.MediaProduction.Editor
{
    /// <summary>
    /// Minimal utility <see cref="EditorWindow"/> that renders a genuine <see cref="UnityEditor.Editor"/>
    /// (with <see cref="EditorGUILayout.InspectorTitlebar"/>) for deterministic offscreen capture.
    /// </summary>
    internal sealed class InspectorCaptureHostWindow : EditorWindow
    {
        private UnityEngine.Object _target;
        private UnityEditor.Editor _editor;
        private float _measuredContentHeight;

        /// <summary>
        /// Measured vertical extent of the rendered inspector content in logical points.
        /// </summary>
        public float MeasuredContentHeight => _measuredContentHeight;

        /// <summary>
        /// Assigns <paramref name="target"/> and creates its genuine custom or default Unity editor.
        /// </summary>
        public void SetTarget(UnityEngine.Object target)
        {
            CleanupEditor();
            _target = target;
            _measuredContentHeight = 0f;
            if (_target != null)
            {
                _editor = UnityEditor.Editor.CreateEditor(_target);
            }
        }

        private void OnGUI()
        {
            if (_target == null || _editor == null)
            {
                return;
            }

            bool prevWideMode = EditorGUIUtility.wideMode;
            bool prevHierarchyMode = EditorGUIUtility.hierarchyMode;
            float prevLabelWidth = EditorGUIUtility.labelWidth;

            try
            {
                EditorGUIUtility.wideMode = true;
                EditorGUIUtility.hierarchyMode = true;
                EditorGUIUtility.labelWidth = Mathf.Clamp(position.width * 0.44f, 145f, 210f);

                EditorGUILayout.BeginVertical();
                EditorGUILayout.InspectorTitlebar(true, _target);
                EditorGUILayout.Space(4f);

                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(10f);
                EditorGUILayout.BeginVertical();
                _editor.OnInspectorGUI();
                EditorGUILayout.Space(8f);
                EditorGUILayout.EndVertical();
                GUILayout.Space(10f);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();

                Rect lastRect = GUILayoutUtility.GetLastRect();
                if (Event.current.type == EventType.Repaint && lastRect.yMax > 1f)
                {
                    _measuredContentHeight = lastRect.yMax;
                }
            }
            finally
            {
                EditorGUIUtility.wideMode = prevWideMode;
                EditorGUIUtility.hierarchyMode = prevHierarchyMode;
                EditorGUIUtility.labelWidth = prevLabelWidth;
            }
        }

        private void OnDestroy()
        {
            CleanupEditor();
        }

        private void CleanupEditor()
        {
            if (_editor != null)
            {
                DestroyImmediate(_editor);
                _editor = null;
            }

            _target = null;
        }
    }
}
