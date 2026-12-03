using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.Unity2DRig
{
    /// <summary>
    /// 保留原有 01_ice_sword_girl 菜单与命令行入口，底层统一委托给通用多角色构建器 Qdao2DSkeletalRigBuilder。
    /// </summary>
    public static class IceSwordGirl2DRigBuilder
    {
        public const string CharacterId = "01_ice_sword_girl";

        [MenuItem("Tools/Qdao/2D Rig/Build 01_ice_sword_girl 2D Skeletal Rig (30fps)")]
        public static void BuildMenu()
        {
            BuildRigAssetBundle();
        }

        public static void BuildFromCommandLine()
        {
            BuildRigAssetBundle();
        }

        public static GameObject BuildRigAssetBundle()
        {
            return Qdao2DSkeletalRigBuilder.BuildCharacterRig(CharacterId);
        }
    }
}
