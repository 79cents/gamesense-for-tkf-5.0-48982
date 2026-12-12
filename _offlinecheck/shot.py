# -*- coding: utf-8 -*-
"""无头 Edge 截图：注入切页/切子页 + 禁动画"""
import os
import sys
import subprocess

SRC = r"D:\Gamesense\06_UI_Preview_Web\index.html"
OUT = r"D:\Gamesense\_offlinecheck"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"

CSS = ("<style>*,*::before,*::after{animation:none!important;transition:none!important}"
       ".gear-pop.open,.combo-pop.open,.popup.open{opacity:1!important;transform:none!important;visibility:visible!important}</style>")


def shot(name, js, w=1500, h=900, budget=9000):
    os.makedirs(OUT, exist_ok=True)
    t = open(SRC, encoding="utf-8").read()
    inject = CSS + '<script>window.addEventListener("load",function(){' + js + '});</script>'
    t = t.replace("</body>", inject + "</body>")
    html = os.path.join(OUT, name + ".html")
    open(html, "w", encoding="utf-8").write(t)
    png = os.path.join(OUT, name + ".png")
    if os.path.exists(png):
        os.remove(png)
    subprocess.run([
        EDGE, "--headless=new", "--disable-gpu", "--hide-scrollbars",
        "--window-size=%d,%d" % (w, h),
        "--virtual-time-budget=%d" % budget,
        "--screenshot=" + png,
        "file:///" + html.replace("\\", "/"),
    ], check=False)
    ok = os.path.exists(png)
    print(name, os.path.getsize(png) if ok else "MISSING")


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "all":
        base = 'applyLang("zh");'
        shot("gap_map_markers", base + 'showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="markers"]\').click();')
        shot("gap_map_minimap", base + 'showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="minimap"]\').click();')
        shot("gap_map_view", base + 'showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="view"]\').click();')
        shot("gap_inv_ammo", base + 'showPage("inventory");document.querySelector(\'.page-panel[data-page="inventory"] .subtab[data-sub="ammo"]\').click();')
        shot("gap_inv_ui", base + 'showPage("inventory");document.querySelector(\'.page-panel[data-page="inventory"] .subtab[data-sub="ui"]\').click();')
        shot("gap_inv_mod", base + 'showPage("inventory");document.querySelector(\'.page-panel[data-page="inventory"] .subtab[data-sub="mod"]\').click();')
        shot("gap_trader", base + 'showPage("trader");')
        shot("gap_combat_misc", base + 'showPage("combat");document.querySelector(\'.page-panel[data-page="combat"] .subtab[data-sub="misc"]\').click();')
        shot("gap_misc_main", base + 'showPage("misc");document.querySelector(\'.page-panel[data-page="misc"] .subtab[data-sub="main"]\').click();')
        shot("gap_misc_perf", base + 'showPage("misc");document.querySelector(\'.page-panel[data-page="misc"] .subtab[data-sub="main"]\').click();setTimeout(function(){var q=document.querySelector(\'.page-panel[data-page="misc"]\');q.scrollTop=q.scrollHeight;},600);')
    elif len(sys.argv) > 1 and sys.argv[1] == "extra":
        base = 'applyLang("zh");'
        shot("gap_gear_colors", base + 'showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="markers"]\').click();setTimeout(function(){try{document.querySelector(\'.page-panel[data-page="map"] .gear[data-gear="markerColor"]\').click();}catch(e){document.body.setAttribute("data-err",e.message);}},700);')
        shot("gap_gear_price", base + 'showPage("trader");setTimeout(function(){document.querySelector(\'.gear[data-gear="price"]\').click();},700);')
        shot("gap_toast_bind", base + 'showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="minimap"]\').click();setTimeout(function(){document.querySelector(\'.page-panel[data-page="map"] .act[data-act="bindMinimap"]\').click();},8400);', budget=9600)
    else:
        shot("gap_probe", 'applyLang("zh");showPage("map");document.querySelector(\'.page-panel[data-page="map"] .subtab[data-sub="markers"]\').click();')
