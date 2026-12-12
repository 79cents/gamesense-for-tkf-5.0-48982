# 当前 UI 定稿截图（2026-12-12 整理）

`index.html` 现在长什么样的参照图。无头 Edge 真实渲染，不是手绘。
只放**当前状态**；被新版取代的 18 张在 `_archive_2026-12-12\`，更早的 66 张过程图在 `_backup\ui_screens_2026-12-11\`。

## 战斗（4 个子页签）

| 文件 | 拍的是 |
| --- | --- |
| `shot_combat_aim.png` | 自瞄：左暴力 15 行、右演技 10 行，暴力开关关着时不显示锁定提示 |
| `shot_combat_weapon.png` | 武器：左火力（全自动 / 射速 / 无限子弹 / 伤害倍数）、右修正（后坐 / 扩散 / 换弹 / 故障） |
| `shot_combat_throw.png` | 投掷：左手雷（快速投掷 / 连投 / 转下一颗 / 不打断冲刺）、右姿势与键位 |
| `shot_combat_input.png` | 操作：左输入（队列 / 原地换弹 / 战术键 / 交互距离）、右显示（HUD / 透明度 / 水印 / 在线人数） |

## 透视绘制

| 文件 | 拍的是 |
| --- | --- |
| `shot_players_v3.png` | 重排后六卡：主控 / 方框 / 骨骼与轮廓 / 信息 / 方位标记 / 标记显示，右列 ESP 预览窗 |
| `shot_nl2.png` | 右侧交互式 ESP 预览：塔科夫版元素全开（框 / 血条 / 骨架 / 标记列 / 物品行） |
| `shot_esp_marks.png` | 同上，改元素清单之前的版本，留作对比 |

## 地图（3 个子页签）

| 文件 | 拍的是 |
| --- | --- |
| `shot_map_markers.png` | 标记：左 MAP 卡（撤离点 + 状态 / BTR / 空投 / 任务 / 过境 / 秘密点 / 物资感知 / 声音指示），右实体标记 + 标记颜色 |
| `shot_map_minimap.png` | 迷你地图九行 + 右侧四个热键绑定 |
| `shot_map_view.png` | 视图九行 + 交互卡（缩放到鼠标位置 / 偷看键 / 缩放键） |

## 世界

| 文件 | 拍的是 |
| --- | --- |
| `shot_world_v2.png` | 七卡：左镜头 / 环境 / 命中与弹道，右视觉修正 / 世界 ESP / 呼叫 / 手雷 |
| `shot_world_clean.png` | 视觉修正删掉 Asus 墙体 / 模型后只剩 4 行（最新） |
| `shot_world_call.png` | 点「空投」之后的 toast |
| `shot_nade_panel.png` | 手雷小分页 + 手雷预测的 12 行齿轮面板 |

## 准星

| 文件 | 拍的是 |
| --- | --- |
| `shot_xh_zh.png` | 实时预览区 + 下拉中文适配 |

## 商人

| 文件 | 拍的是 |
| --- | --- |
| `shot_trader_rep.png` | 「商人 · 声望」卡（商人 / 好感度 / 消费额 / 应用） |
| `shot_trader_flow.png` | 五张卡两列：价格显示 / 快速售卖 / 交易流程 / 跳蚤市场 / 商人·声望 |

## 库存（4 个子页签 + 物品浏览窗）

| 文件 | 拍的是 |
| --- | --- |
| `shot_inv_give.png` | 物品：给予合成一卡（物品浏览 + 预设两个给予按钮）、生产建造独立一卡 |
| `shot_inv_ammo.png` | 装弹：左装弹参数、右弹匣预设 |
| `shot_inv_ui.png` | 界面：左库存 UI、右窗口输入 |
| `shot_inv_mod.png` | 改枪：左检视、右配件树 |
| `shot_inv_open.png` | 物品浏览窗刚打开：居中摆放，标题栏就是拖动条 |
| `shot_inv_browser.png` | 浏览窗点「弹药」分类，列表只剩 5 条，详情跟着切到 5.45 BS |
| `shot_inv_search.png` | 同一个窗口，搜索框输 `74` 过滤，只剩 AK-74M |

## 杂项（5 个子页签）

| 文件 | 拍的是 |
| --- | --- |
| `shot_misc_main_v2.png` | 常规：左战局四行、右物品栏七行 |
| `shot_misc_search.png` | 搜索：左快速搜索四行、右界面窗口 |
| `shot_misc_perf_v2.png` | 性能：左优化五项、右效果四项 |
| `shot_misc_surv3.png` | 生存：左无敌 + 生存·无限，右生存·医疗八行 |
| `shot_misc_save_v2.png` | 存档：技能卡 + 存档数据卡 |

## 全局

| 文件 | 拍的是 |
| --- | --- |
| `shot_kw_fin.png` | 快捷键全局窗口：五列、分组卡片、路径去重 |
| `shot_bind_toast.png` | 点「绑定」之后的 toast |
| `shot_raid_nogear.png` | 战局卡删掉齿轮之后（四行只有开关） |

---

**复现方式**：无头 Edge 截 `index.html` 必须注入
`*,*::before,*::after{animation:none!important;transition:none!important}`，
否则 `pageIn` 入场动画停在中途、整页发灰看着像坏了。浮层（`.popup` / `.gear-pop` / `.kw-window`）
在无头里常常查得到 DOM 但截图不显示，属已知渲染差异，真实浏览器正常。
