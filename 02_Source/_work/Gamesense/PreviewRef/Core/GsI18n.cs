using System.Collections.Generic;

namespace Gamesense.Preview
{
    /// <summary>
    /// 轻量 i18n：以英文原文为 key，中文为译文。预览阶段内存字典；回灌插件可换外置语言文件。
    /// T(en) 在中文模式返回译文，其余原样返回。
    /// </summary>
    public static class GsI18n
    {
        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>
        {
            // 侧栏分组
            { "GAME", "游戏" },
            { "VISUALS", "视觉" },
            { "MISC", "杂项" },
            { "CONFIG", "配置" },
            // 侧栏页签
            { "Combat", "战斗" },
            { "Map", "地图" },
            { "Trader", "商人" },
            { "Players", "玩家" },
            { "Loot", "战利品" },
            { "World", "世界" },
            { "Crosshair", "准星" },
            { "Misc", "杂项" },
            { "Configs", "配置" },
            // 卡片标题
            { "PLAYERS", "玩家" },
            { "LOOT", "战利品" },
            { "COMBAT", "战斗" },
            { "MAP", "地图" },
            // PLAYERS 卡
            { "Player ESP", "玩家透视" },
            { "Character Outline", "角色描边" },
            { "Bone Skeleton", "骨骼" },
            { "Health Bar", "血条" },
            { "Distance Label", "距离标签" },
            { "Name / Role Tag", "名称 / 头衔" },
            { "Outline Color", "描边颜色" },
            { "Render Distance", "渲染距离" },
            // LOOT 卡
            { "Loot ESP", "战利品透视" },
            { "Item Value Tint", "物品价值着色" },
            { "Hidden Stash Marker", "隐藏储藏点标记" },
            { "Backpack Marker", "背包标记" },
            { "Corpse Marker", "尸体标记" },
            { "Loot Filter", "战利品过滤" },
            { "Min Item Value", "最低物品价值" },
            // COMBAT 卡
            { "No Recoil", "无后坐" },
            { "No Spread", "无散布" },
            { "Auto Fire Mode", "自动开火" },
            { "Continuous Heal", "持续治疗" },
            { "Medical Enhance", "医疗强化" },
            { "Quick Reload", "快速换弹" },
            { "Malfunction Auto Fix", "故障自动修复" },
            { "Interact Distance", "交互距离" },
            // MAP 卡
            { "Extract Markers", "撤离点标记" },
            { "BTR Marker", "BTR 标记" },
            { "Airdrop Marker", "空投标记" },
            { "Quest Marker", "任务标记" },
            { "Transit Marker", "换乘点标记" },
            { "Secret / Heli Crash", "秘密点 / 坠机点" },
            { "Loot Sense", "战利品感知" },
            { "Sound Indicators", "声音指示器" },
            // 设置
            { "Language", "语言" },
            { "Anim Speed", "动画速度" },
            { "Menu Scale", "菜单缩放" },
            { "Auto Save", "自动保存" },
            { "Settings", "设置" },
            // cfg 页
            { "My Items", "我的配置" },
            { "Last Modified", "最近修改" },
            { "Name", "名称" },
            { "Author", "作者" },
            { "Import", "导入" },
            { "Export", "导出" },
            { "Create", "新建" },
            { "Save", "保存" },
            { "Load", "加载" },
            { "_note", "仅本地 .cfg 文件，无网络。导出文件分享，他人导入即可。" },
            // 下拉选项：颜色
            { "Red", "红" },
            { "Blue", "蓝" },
            { "Green", "绿" },
            { "Purple", "紫" },
            { "Orange", "橙" },
            // 下拉选项：战利品筛选
            { "Keys", "钥匙" },
            { "Valuables", "贵重品" },
            { "Medical", "医疗" },
            { "Ammo", "弹药" },
            { "Gear", "装备" },
            // 下拉选项：预设
            { "Default", "默认" },
            { "Legit", "合法" },
            { "Rage", "狂暴" },
            { "Stealth", "潜行" },
            { "Select", "选择" },
        };

        public static bool IsZh => GsSettings.Language == "中文";

        /// <summary>取当前语言文案；中文模式命中译文，否则原样返回。</summary>
        public static string T(string en)
        {
            if (!IsZh) return en;
            return Zh.TryGetValue(en, out var zh) ? zh : en;
        }
    }
}
