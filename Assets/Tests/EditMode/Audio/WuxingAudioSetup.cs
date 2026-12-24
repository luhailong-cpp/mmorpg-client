#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using MmorpgClient.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace MmorpgClient.Tests.EditMode.Audio
{
    /// <summary>
    /// 编辑器资产构建工具：使用 Unity 内置 AudioMixerController 生成真实的
    /// Resources/Audio/WuxingAudioMixer.mixer（Master / BGM->BGMDuck / SFX / UI）
    /// 与 5 个对数分贝暴露参数，并配置全量音频/五行特效贴图导入参数。
    /// </summary>
    public static class WuxingAudioSetup
    {
        public const string MixerAssetPath = "Assets/Resources/Audio/WuxingAudioMixer.mixer";

        [MenuItem("Tools/DaoGame/Audio/Rebuild Wuxing AudioMixer & Import Settings")]
        public static void EnsureMixerAndImportSettings()
        {
            BuildWuxingAudioMixer();
            ConfigureAudioImporters();
            ConfigureWuxingVfxImporters();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void BuildWuxingAudioMixer()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MixerAssetPath) ?? "Assets/Resources/Audio");

            var editorAsm = typeof(Editor).Assembly;
            var ctrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController", throwOnError: true);
            var groupType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController", throwOnError: true);
            var snapshotType = editorAsm.GetType("UnityEditor.Audio.AudioMixerSnapshotController", throwOnError: true);
            var groupPathType = editorAsm.GetType("UnityEditor.Audio.AudioGroupParameterPath", throwOnError: true);
            var exposedParamType = editorAsm.GetType("UnityEditor.Audio.ExposedAudioParameter", throwOnError: true);

            if (File.Exists(MixerAssetPath))
                AssetDatabase.DeleteAsset(MixerAssetPath);

            var createMethod = ctrlType.GetMethod("CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var controller = createMethod.Invoke(null, new object[] { MixerAssetPath });
            if (controller == null)
                throw new InvalidOperationException("CreateMixerControllerAtPath returned null.");

            var masterProp = ctrlType.GetProperty("masterGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var startSnapshotProp = ctrlType.GetProperty("startSnapshot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var masterGroup = masterProp.GetValue(controller);
            var startSnapshot = startSnapshotProp.GetValue(controller);

            var createNewGroup = ctrlType.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var addChild = ctrlType.GetMethod("AddChildToParent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var bgmGroup = createNewGroup.Invoke(controller, new object[] { AudioMixMath.GroupBgm, false });
            addChild.Invoke(controller, new object[] { bgmGroup, masterGroup });

            var bgmDuckGroup = createNewGroup.Invoke(controller, new object[] { AudioMixMath.GroupBgmDuck, false });
            addChild.Invoke(controller, new object[] { bgmDuckGroup, bgmGroup });

            var sfxGroup = createNewGroup.Invoke(controller, new object[] { AudioMixMath.GroupSfx, false });
            addChild.Invoke(controller, new object[] { sfxGroup, masterGroup });

            var uiGroup = createNewGroup.Invoke(controller, new object[] { AudioMixMath.GroupUi, false });
            addChild.Invoke(controller, new object[] { uiGroup, masterGroup });

            var getVolumeGuid = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var setVolumeValue = groupType.GetMethod("SetValueForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { ctrlType, snapshotType, typeof(float) }, null);
            var addExposed = ctrlType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var exposedProp = ctrlType.GetProperty("exposedParameters", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var guidField = exposedParamType.GetField("guid", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var nameField = exposedParamType.GetField("name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            void ExposeVolume(object group, string exposedName)
            {
                if (setVolumeValue != null)
                    setVolumeValue.Invoke(group, new[] { controller, startSnapshot, 0f });
                object guidObj = getVolumeGuid.Invoke(group, null);
                object pathObj = Activator.CreateInstance(groupPathType, new[] { group, guidObj });
                addExposed.Invoke(controller, new[] { pathObj });
                var arr = (Array)exposedProp.GetValue(controller);
                if (arr == null) return;
                for (int i = 0; i < arr.Length; i++)
                {
                    object boxedParam = arr.GetValue(i);
                    if (Equals(guidField.GetValue(boxedParam), guidObj))
                    {
                        nameField.SetValue(boxedParam, exposedName);
                        arr.SetValue(boxedParam, i);
                        exposedProp.SetValue(controller, arr);
                        break;
                    }
                }
            }

            ExposeVolume(masterGroup, AudioMixMath.ParamMasterDb);
            ExposeVolume(bgmGroup, AudioMixMath.ParamBgmDb);
            ExposeVolume(bgmDuckGroup, AudioMixMath.ParamBgmDuckDb);
            ExposeVolume(sfxGroup, AudioMixMath.ParamSfxDb);
            ExposeVolume(uiGroup, AudioMixMath.ParamUiDb);

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();
        }

        public static void ConfigureAudioImporters()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Audio" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isBgm = path.IndexOf("/BGM/", StringComparison.OrdinalIgnoreCase) >= 0;
                bool targetForceToMono = !isBgm; // 2D 立体声场景/战斗音乐保留声场；短促 SFX/UI 单声道省内存
                bool changed = false;

                if (importer.forceToMono != targetForceToMono)
                {
                    importer.forceToMono = targetForceToMono;
                    changed = true;
                }
                // 严禁开启 loadInBackground + preloadAudioData=false，否则首播 Play() 静默丢失（见 optimize-audio troubleshooting）。
                if (importer.loadInBackground)
                {
                    importer.loadInBackground = false;
                    changed = true;
                }

                var settings = importer.defaultSampleSettings;
                var targetLoad = isBgm ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                var targetComp = AudioCompressionFormat.Vorbis;
                float targetQuality = isBgm ? 0.58f : 0.72f;

                if (settings.loadType != targetLoad ||
                    settings.compressionFormat != targetComp ||
                    !settings.preloadAudioData ||
                    Mathf.Abs(settings.quality - targetQuality) > 0.01f)
                {
                    settings.loadType = targetLoad;
                    settings.compressionFormat = targetComp;
                    settings.quality = targetQuality;
                    settings.preloadAudioData = true;
                    settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    importer.defaultSampleSettings = settings;
                    changed = true;
                }

                if (changed) importer.SaveAndReimport();
            }
        }

        public static void ConfigureWuxingVfxImporters()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources/Battle/Fx")) return;
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Battle/Fx" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.IndexOf("wuxing_", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool changed = false;
                if (importer.textureType != TextureImporterType.Default)
                {
                    importer.textureType = TextureImporterType.Default;
                    changed = true;
                }
                if (!importer.alphaIsTransparency)
                {
                    importer.alphaIsTransparency = true;
                    changed = true;
                }
                if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; changed = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    changed = true;
                }
                if (importer.maxTextureSize != 4096) { importer.maxTextureSize = 4096; changed = true; }
                if (changed) importer.SaveAndReimport();
            }
        }
    }
}
#endif
