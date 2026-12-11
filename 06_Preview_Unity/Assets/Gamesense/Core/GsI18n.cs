using System.Collections.Generic;

namespace Gamesense.Preview
{
    /// <summary>
    /// 轻量 i18n：英文原文为 key、中文为译文，逐条对应 05_UI_Preview 的 I18N.zh 与 OPT_ZH。
    /// T(en) 在中文模式返回译文，其余原样返回。
    /// </summary>
    public static class GsI18n
    {
        // 扁平 "key","value" 序列建表：重复键自动取第一次出现，字典初始化永不抛异常
        private static readonly Dictionary<string, string> Zh = Make(new[]
        {
            "GAME", "游戏", "VISUALS", "视觉", "MISC", "杂项", "CONFIG", "配置",
            "Combat", "战斗", "Map", "地图", "Trader", "商人", "ESP", "透视绘制",
            "Loot", "物资", "World", "世界", "Crosshair", "准星", "Configs", "配置文件",
            "ESP · MAIN", "透视绘制 · 主控", "ESP · BOX", "透视绘制 · 方框", "ESP · SKELETON", "透视绘制 · 骨骼", "ESP · INFO", "透视绘制 · 信息",
            "ESP · CHAMS", "透视绘制 · 轮廓", "AIMBOT · LEGIT", "自瞄 · 演技", "AIMBOT · RAGE", "自瞄 · 暴力", "COMBAT · LIGHT", "战斗 · 演技",
            "COMBAT · RAGE", "战斗 · 暴力", "Main", "主功能", "Environment", "环境", "World ESP", "世界 ESP",
            "Other", "其他", "Enable ESP", "启用透视绘制", "Visible Only", "仅可见目标", "Faction Filter", "阵营过滤",
            "Render Distance", "渲染距离", "Box Style", "方框样式", "Box Color", "方框颜色", "Filled Box", "填充方框",
            "Fill Opacity", "填充透明度", "Outline Thickness", "描边粗细", "Bone Skeleton", "骨骼", "Head Circle", "头部圆圈",
            "Snapline", "指向连线", "Name / Role Tag", "名称 / 身份标签", "Weapon / Holding", "手持武器", "Distance Label", "距离标签",
            "Health Bar", "血条", "Armor / Gear", "护甲 / 装备", "Text Size", "文字大小", "Character Outline", "角色轮廓",
            "Outline Glow", "轮廓发光", "Off-screen Arrows", "屏幕外箭头", "Loot ESP", "物资透视", "Item Value Tint", "物品价值着色",
            "Hidden Stash Marker", "隐藏储物点标记", "Backpack Marker", "背包标记", "Corpse Marker", "尸体标记", "Loot Filter", "物资过滤",
            "Min Item Value", "最低物品价值", "Legit Aim", "演技自瞄", "FOV Radius", "FOV 范围", "Aim Smooth", "自瞄平滑",
            "Target Bone", "瞄准部位", "Aim Key", "瞄准按键", "Triggerbot", "扳机机器人", "Trigger Delay", "扳机延迟",
            "Humanize Jitter", "人体化抖动", "Rage is enabled — Light settings are locked. Turn off Rage options first.", "暴力已启用 — 演技设置当前锁定，关闭暴力选项后才能修改。", "No Recoil", "无后坐", "No Spread", "无扩散",
            "Quick Reload", "快速换弹", "Malfunction Auto Fix", "故障自动修复", "Enable Aimbot", "启用自瞄", "Target Priority", "目标优先",
            "Max Distance", "最大距离", "Draw FOV Circle", "显示 FOV 圈", "Movement Prediction", "移动预判", "Players Only (Ignore AI)", "仅玩家（忽略 AI）",
            "Auto Fire Mode", "自动开火模式", "Continuous Heal", "持续治疗", "Medical Enhance", "医疗增强", "Interact Distance", "交互距离",
            "Extract Markers", "撤离点标记", "BTR Marker", "BTR 标记", "Airdrop Marker", "空投标记", "Quest Marker", "任务点标记",
            "Transit Marker", "转场标记", "Secret / Heli Crash", "秘密点 / 坠机", "Loot Sense", "物资感知", "Sound Indicators", "声音指示",
            "Field of view", "视野范围", "Override zoom", "覆盖缩放", "Force thirdperson", "强制第三人称", "Visual recoil", "视觉后坐力",
            "Remove effects", "移除效果", "Night mode", "夜间模式", "Static props", "静态物体", "Post processing", "后处理",
            "Fog override", "雾效修改", "Skybox override", "天空盒修改", "Lighting", "光照", "Bomb", "炸弹",
            "Weapons", "武器", "Grenades", "手雷", "Hit marker", "命中标记", "Hit sound", "命中音效",
            "Bullet impact", "子弹落点", "Grenade prediction", "手雷预测", "Grenade proximity", "手雷接近警告", "Asus walls", "Asus 墙体",
            "Asus models", "Asus 模型", "Instant zoom", "瞬间开镜", "Force viewmodel", "强制 Viewmodel", "Force 2x scope", "强制二倍镜",
            "Scope mask", "镜面覆盖", "Distance", "距离", "Ignore walls", "忽略墙体", "Density", "浓度",
            "Ignore model occlusion", "忽略模型遮挡", "Force in spectator", "观战时强制", "Headshot", "爆头", "Body hit", "身体命中",
            "Kill sound", "击杀音效", "Volume", "音量", "Color", "颜色", "Hit color", "命中颜色",
            "3D marker", "3D 标记", "Damage marker", "伤害标记", "Impact color", "弹孔颜色", "Impact size", "弹孔大小",
            "Fade time", "停留时间", "Local only", "仅本地可见", "Frag grenades", "破片手雷", "Smoke grenades", "烟雾弹",
            "Flash grenades", "闪光弹", "Frag marker", "破片标记", "Off", "关", "All", "全部",
            "PMC", "PMC", "Scav", "Scav", "Boss", "Boss", "2D Box", "2D 框",
            "3D Box", "3D 框", "Corner", "角标", "Red", "红", "Blue", "蓝",
            "Green", "绿", "Purple", "紫", "Orange", "橙", "Keys", "钥匙",
            "Valuables", "贵重品", "Medical", "医疗", "Ammo", "弹药", "Gear", "装备",
            "Head", "头部", "Neck", "颈部", "Chest", "胸部", "Stomach", "腹部",
            "Nearest", "最近", "Lowest HP", "血量最低", "Threat", "威胁最大", "Right Mouse", "右键",
            "Left Mouse", "左键", "Left Shift", "左 Shift", "Left Alt", "左 Alt", "Always", "始终",
            "Remove All", "全部移除", "Partial", "部分移除", "Flash", "闪光", "Smoke", "烟雾渲染",
            "Post", "后处理", "Override", "覆盖", "Multiply", "叠加", "Clouds", "云层",
            "Clear", "晴朗", "Day", "白天", "Noon", "中午", "Night", "夜晚",
            "Custom", "自定义", "Disabled", "关闭", "Sniper, Penetration", "狙击准星, 穿透", "Sniper", "狙击准星",
            "Penetration", "穿透", "Remove Mask", "移除遮罩", "Keep", "保留", "Fade", "渐隐",
            "Wood", "木板", "Glass", "玻璃", "Metal", "金属", "Select", "选择",
            "Features coming soon", "功能开发中", "Save", "保存", "Settings", "设置", "About Gamesense", "关于 Gamesense",
            "Auto Save", "自动保存", "Language", "语言", "Menu Scale", "菜单缩放", "Anim Speed", "动画速度",
            "Style", "样式", "Username", "用户名", "Branch", "其余分支", "Preview", "预览版",
            "Updated", "关于更新", "License expires", "授权有效期", "Never", "永久", "Gamesense © 2026 · local preview only", "Gamesense © 2026 · 仅供本地预览",
            "Interactive ESP Preview", "交互式 ESP 预览", "Manage elements", "管理元素", "Preview help", "预览帮助", "· Hold M1 to move elements", "· 按住 M1 移动元素",
            "· Use M2 to edit element options", "· 使用 M2 编辑元素选项", "· Wheel to resize", "· 滚轮调整大小", "Element animation", "元素动画", "Dormant animation", "休眠动画",
            "Death animation", "死亡动画", "Dormant interpolation", "休眠插值", "Global DPI scale", "全局 DPI 缩放", "MainTab", "主要",
            "Markers", "标记", "Items", "物品", "My Items", "我的物品", "Last Modified", "最近修改",
            "Name", "名称", "Author", "作者", "Import", "导入", "Export", "导出",
            "Create", "创建", "Load", "加载", "Default", "默认", "Legit", "合法",
            "Light", "演技", "Rage", "暴力", "Stealth", "潜行", "Market", "市场", "Recently deleted", "最近删除",
            // 侧窗「管理元素」三组标签
            "Box", "方框", "Health", "生命值", "Skeleton", "骨骼", "Armor", "护甲",
            "Blind", "致盲", "Scoped", "开镜", "Reload", "换弹", "Carrying bomb", "携带炸弹",
            "Hostage", "人质", "Defusing", "拆包", "Pin pulled", "已拉环", "Delay", "延迟",
            "Money", "金钱", "Item name", "物品名称", "Icon", "图标", "Grenade", "手雷", "Taser", "电击枪",
            "Misc", "杂项",
        });

        private static Dictionary<string, string> Make(string[] kv)
        {
            var d = new Dictionary<string, string>(kv.Length / 2);
            for (int i = 0; i + 1 < kv.Length; i += 2)
                if (!d.ContainsKey(kv[i])) d[kv[i]] = kv[i + 1];
            return d;
        }

        public static bool IsZh => GsSettings.Language == "中文";

        /// <summary>取当前语言文案；中文模式命中译文，否则原样返回。</summary>
        public static string T(string en)
        {
            if (string.IsNullOrEmpty(en)) return en;
            if (!IsZh) return en;
            return Zh.TryGetValue(en, out var zh) ? zh : en;
        }

        /// <summary>语言名显示（设置窗下拉用）。</summary>
        public static string LangName(bool zh) => zh ? "中文" : "English";

        public static string LangCode => IsZh ? "zh" : "en";
    }
}
