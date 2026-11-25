using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

// hurss/fonts 저장소의 도스이야기(DOSIyagiBoldface.ttf, MIT) 기반 동적 TMP_FontAsset 생성 및
// 프로젝트 전체 UI 프리팹·씬·TMP Settings 일괄 적용 빌더.
// 주의: 기존 NotoSansKR-Medium SDF.asset은 수정하지 않고 Fallback 참조로만 연결해 결손 글리프를 0으로 유지한다.
public static class BelleEpoqueFontBuilder
{
    public const string TTF_PATH = "Assets/Fonts/DOSIyagi/DOSIyagiBoldface.ttf";
    public const string DOS_FONT_ASSET_PATH = "Assets/TextMesh Pro/Resources/Fonts & Materials/DOSIyagi SDF.asset";
    public const string NOTO_FALLBACK_PATH = "Assets/TextMesh Pro/Resources/Fonts & Materials/NotoSansKR-Medium SDF.asset";
    public const string TMP_SETTINGS_PATH = "Assets/TextMesh Pro/Resources/TMP Settings.asset";

    [MenuItem("Tools/MyJG/UI/Relayout/Build DOSIyagi Font Asset & Apply")]
    static void BuildFromMenu()
    {
        var log = new StringBuilder();
        var font = EnsureDosIyagiFontAsset(log);
        if (font) ApplyFontToAllUI(font, log);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[BelleEpoqueFontBuilder]\n" + log);
    }

    public static TMP_FontAsset EnsureDosIyagiFontAsset(StringBuilder _log)
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DOS_FONT_ASSET_PATH);
        var notoFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NOTO_FALLBACK_PATH);

        if (!existing)
        {
            var sourceFont = AssetDatabase.LoadAssetAtPath<Font>(TTF_PATH);
            if (!sourceFont)
            {
                AssetDatabase.ImportAsset(TTF_PATH, ImportAssetOptions.ForceSynchronousImport);
                sourceFont = AssetDatabase.LoadAssetAtPath<Font>(TTF_PATH);
            }
            if (!sourceFont)
            {
                _log?.AppendLine($"[WARN] 도스이야기 TTF 없음: {TTF_PATH} → 기존 폰트 유지");
                return notoFallback;
            }

            // 픽셀·비트맵 스타일 폰트를 모든 크기에서 또렷하고 한글 전 음절 동적 지원하도록 SDFAA_HINTED Dynamic 아틀라스로 생성
            var created = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                48,
                4,
                GlyphRenderMode.SDFAA_HINTED,
                2048,
                2048,
                AtlasPopulationMode.Dynamic,
                true);

            created.name = "DOSIyagi SDF";
            Directory.CreateDirectory(Path.GetDirectoryName(DOS_FONT_ASSET_PATH));
            AssetDatabase.CreateAsset(created, DOS_FONT_ASSET_PATH);

            if (created.material)
            {
                created.material.name = "DOSIyagi SDF Material";
                AssetDatabase.AddObjectToAsset(created.material, created);
            }
            if (created.atlasTextures != null)
            {
                for (int i = 0; i < created.atlasTextures.Length; i++)
                {
                    var tex = created.atlasTextures[i];
                    if (tex)
                    {
                        tex.name = $"DOSIyagi SDF Atlas {i}";
                        AssetDatabase.AddObjectToAsset(tex, created);
                    }
                }
            }
            existing = created;
            _log?.AppendLine($"DOSIyagi Dynamic SDF FontAsset 신규 생성 → {DOS_FONT_ASSET_PATH}");
        }

        // 특수 기호(★, ◀, ▶, × 등) 누락 방지를 위해 NotoSansKR-Medium SDF를 읽기 전용 Fallback으로 연결
        if (existing && notoFallback)
        {
            if (existing.fallbackFontAssetTable == null)
            {
                existing.fallbackFontAssetTable = new List<TMP_FontAsset>();
            }
            if (!existing.fallbackFontAssetTable.Contains(notoFallback))
            {
                existing.fallbackFontAssetTable.Add(notoFallback);
                EditorUtility.SetDirty(existing);
            }
        }

        // TMP Settings 기본 폰트를 DOSIyagi SDF로 지정 (런타임 생성 TMP 텍스트도 자동 적용)
        var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(TMP_SETTINGS_PATH);
        if (settings && existing)
        {
            var so = new SerializedObject(settings);
            var defProp = so.FindProperty("m_defaultFontAsset");
            if (defProp != null && defProp.objectReferenceValue != existing)
            {
                defProp.objectReferenceValue = existing;
            }
            var fbProp = so.FindProperty("m_fallbackFontAssets");
            if (fbProp != null && notoFallback)
            {
                bool hasNoto = false;
                for (int i = 0; i < fbProp.arraySize; i++)
                {
                    if (fbProp.GetArrayElementAtIndex(i).objectReferenceValue == notoFallback)
                    {
                        hasNoto = true;
                        break;
                    }
                }
                if (!hasNoto)
                {
                    int idx = fbProp.arraySize;
                    fbProp.InsertArrayElementAtIndex(idx);
                    fbProp.GetArrayElementAtIndex(idx).objectReferenceValue = notoFallback;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            _log?.AppendLine("TMP Settings 기본 폰트 → DOSIyagi SDF (+ NotoSansKR Fallback)");
        }

        AssetDatabase.SaveAssets();
        return existing;
    }

    // 모든 UI 프리팹과 씬(Title, Game)의 TMP_Text에 도스이야기 폰트를 일괄 적용한다.
    public static void ApplyFontToAllUI(TMP_FontAsset _font, StringBuilder _log)
    {
        if (!_font) return;

        var prefabPaths = new List<string>();
        if (Directory.Exists("Assets/Art/UI"))
        {
            prefabPaths.AddRange(Directory.GetFiles("Assets/Art/UI", "*.prefab", SearchOption.AllDirectories));
        }
        foreach (string extra in new[]
        {
            "Assets/Art/PuzzleItemTooltip.prefab",
            "Assets/Art/PuzzleWorldMap.prefab",
            "Assets/Art/PuzzleSynergyChart.prefab"
        })
        {
            if (File.Exists(extra)) prefabPaths.Add(extra);
        }

        int updatedPrefabs = 0;
        int updatedLabels = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string rawPath in prefabPaths)
            {
                string path = rawPath.Replace('\\', '/');
                GameObject root = null;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(path);
                    if (!root) continue;
                    int changed = ReplaceFontsInHierarchy(root, _font);
                    if (changed > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        updatedPrefabs++;
                        updatedLabels += changed;
                    }
                }
                catch (Exception ex)
                {
                    _log?.AppendLine($"[WARN] 폰트 교체 건너뜀 ({path}): {ex.Message}");
                }
                finally
                {
                    if (root) PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        // Title / Game 씬 내부에 직접 배치된 TMP_Text도 갱신 (현재 열린 씬 보존)
        int updatedScenes = 0;
        if (!Application.isPlaying)
        {
            string prevScene = SceneManager.GetActiveScene().path;
            foreach (string scenePath in new[] { "Assets/Scenes/Title.unity", "Assets/Scenes/Game.unity" })
            {
                if (!File.Exists(scenePath)) continue;
                var sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                int changed = 0;
                foreach (var rootObj in sc.GetRootGameObjects())
                {
                    changed += ReplaceFontsInHierarchy(rootObj, _font);
                }
                if (changed > 0)
                {
                    EditorSceneManager.SaveScene(sc);
                    updatedScenes++;
                    updatedLabels += changed;
                }
            }
            if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
            {
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }
        }

        _log?.AppendLine($"DOSIyagi 폰트 전역 교체 완료: 프리팹 {updatedPrefabs}종, 씬 {updatedScenes}종, 총 TMP 라벨 {updatedLabels}개");
    }

    static int ReplaceFontsInHierarchy(GameObject _root, TMP_FontAsset _font)
    {
        int changed = 0;
        foreach (var tmp in _root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!tmp) continue;
            if (tmp.font != _font)
            {
                tmp.font = _font;
                if (_font.material) tmp.fontSharedMaterial = _font.material;
                EditorUtility.SetDirty(tmp);
                changed++;
            }
        }
        return changed;
    }
}
