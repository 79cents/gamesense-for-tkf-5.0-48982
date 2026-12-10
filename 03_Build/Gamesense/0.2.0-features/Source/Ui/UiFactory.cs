using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.Ui;

/// <summary>
/// uGUI 子节点 / 文本 / 图片 / 按钮 / 布局组的最小工厂。
/// 规范：每个文本 / 图片都建独立子节点，同一 GameObject 绝不挂第二个 Graphic。
/// 布局一律用锚点拉伸 + 布局组，不依赖手动绝对 Y 坐标，避免叠字错位。
/// </summary>
public static class UiFactory
{
    /// <summary>创建带 RectTransform 的子节点，重置锚点 / 位置 / 缩放。</summary>
    public static GameObject CreateRectChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.AddComponent<RectTransform>();
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.localPosition = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        return go;
    }

    /// <summary>锚点铺满父节点。</summary>
    public static RectTransform Stretch(GameObject go)
    {
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    /// <summary>在节点上挂 TextMeshProUGUI 并返回。注意：同一 GameObject 只能挂一个 Graphic。</summary>
    public static TextMeshProUGUI CreateText(GameObject host, string text, int fontSize = 13)
    {
        var tmp = host.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.autoSizeTextContainer = false;
        tmp.color = Color.white;
        tmp.fontSize = fontSize;
        tmp.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        return tmp;
    }

    /// <summary>在父节点下新建一个独立子节点并挂文本（推荐，避免同一对象重复挂 Graphic）。</summary>
    public static TextMeshProUGUI CreateTextChild(Transform parent, string name, string text, int fontSize = 13)
    {
        var go = CreateRectChild(parent, name);
        return CreateText(go, text, fontSize);
    }

    /// <summary>建一个纯色 Image。</summary>
    public static Image CreateImage(GameObject host, Color color, bool raycast = true)
    {
        var img = host.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    /// <summary>圆角背景（uGUI 无内置圆角，纯色占位；后续可接圆角 sprite / 材质）。</summary>
    public static Image CreateRoundedImage(GameObject host, Color color, int radius, bool raycast = true)
    {
        return CreateImage(host, color, raycast);
    }

    /// <summary>挂 Button 并绑定点击回调，返回 Button 与背景 Image。</summary>
    public static Button CreateButton(GameObject host, System.Action onClick)
    {
        var img = host.GetComponent<Image>();
        if (img == null) img = host.AddComponent<Image>();
        img.raycastTarget = true;
        var btn = host.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());
        return btn;
    }

    /// <summary>挂水平布局组并返回。</summary>
    public static HorizontalLayoutGroup AddHLayout(GameObject go, int padL, int padR, int padT, int padB, int spacing,
        TextAnchor align = TextAnchor.MiddleLeft, bool controlWidth = true, bool controlHeight = true)
    {
        var g = go.AddComponent<HorizontalLayoutGroup>();
        g.padding = new RectOffset(padL, padR, padT, padB);
        g.spacing = spacing;
        g.childAlignment = align;
        g.childControlWidth = controlWidth;
        g.childControlHeight = controlHeight;
        g.childForceExpandWidth = true;
        g.childForceExpandHeight = true;
        return g;
    }

    /// <summary>挂垂直布局组并返回。</summary>
    public static VerticalLayoutGroup AddVLayout(GameObject go, int padL, int padR, int padT, int padB, int spacing,
        TextAnchor align = TextAnchor.UpperLeft, bool controlWidth = true, bool controlHeight = true)
    {
        var g = go.AddComponent<VerticalLayoutGroup>();
        g.padding = new RectOffset(padL, padR, padT, padB);
        g.spacing = spacing;
        g.childAlignment = align;
        g.childControlWidth = controlWidth;
        g.childControlHeight = controlHeight;
        g.childForceExpandWidth = true;
        g.childForceExpandHeight = true;
        return g;
    }

    /// <summary>挂内容尺寸适配（垂直方向）。</summary>
    public static ContentSizeFitter AddVSizeFitter(GameObject go)
    {
        var f = go.AddComponent<ContentSizeFitter>();
        f.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return f;
    }

    /// <summary>给子节点加 LayoutElement 控制固定宽高 / 灵活度。</summary>
    public static LayoutElement AddLayoutElement(GameObject go, float? width = null, float? height = null,
        float flexW = 0, float flexH = 0)
    {
        var le = go.AddComponent<LayoutElement>();
        if (width.HasValue) le.preferredWidth = width.Value;
        if (height.HasValue) le.preferredHeight = height.Value;
        le.flexibleWidth = flexW;
        le.flexibleHeight = flexH;
        return le;
    }
}
