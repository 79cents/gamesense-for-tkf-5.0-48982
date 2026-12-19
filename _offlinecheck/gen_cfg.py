# -*- coding: utf-8 -*-
"""按 GsConfigIO 的规则，从 ui_schema.json 生成 .cfg（默认配置）。
—— 这里是 GsConfigIO.Fingerprint() / Build() / Encode() 的离线等价实现，
   schema 一改（加/删/换行）就得重跑一遍，否则 dll 里的 default.cfg 会被判「结构不符」整份拒绝。

用法：
  python _offlinecheck/gen_cfg.py 02_Source/_work/Gamesense/Resources/ui_schema.json
      只看指纹和全文
  python _offlinecheck/gen_cfg.py .../ui_schema.json --check .../default.cfg
      和现有 cfg 逐行比对（改完 schema 后确认只差预期的那几行）
  python _offlinecheck/gen_cfg.py .../ui_schema.json --write .../default.cfg
      重写（safe.cfg 与它内容一致，写完直接复制一份）

对应关系：
  RowKind { Switch=0, Slider=1, Combo=2, Act=3, Dot=4, Plain=5, Note=6, Audio=7 }
  指纹只喂 数量 与 控件类型，不看文案；键是 page.block.col.card.row 五级索引。
"""
import json
import sys

KIND = {'switch': 0, 'slider': 1, 'combo': 2, 'act': 3, 'dot': 4, 'plain': 5, 'note': 6, 'audio': 7}
HEADER = '# Gamesense config v1'
PRIME = 16777619


def kind(row):
    return KIND.get(row.get('t', 'plain'), 5)


def fingerprint(s):
    h = 2166136261
    for pg in s['pages']:
        h = ((h ^ len(pg.get('blocks', []))) * PRIME) & 0xFFFFFFFF
        for blk in pg.get('blocks', []):
            h = ((h ^ len(blk.get('cols', []))) * PRIME) & 0xFFFFFFFF
            for col in blk.get('cols', []):
                h = ((h ^ len(col)) * PRIME) & 0xFFFFFFFF
                for card in col:
                    rows = card.get('rows', [])
                    h = ((h ^ len(rows)) * PRIME) & 0xFFFFFFFF
                    for r in rows:
                        h = ((h ^ kind(r)) * PRIME) & 0xFFFFFFFF
    return '%08x' % h


def num(v):
    """整数值的浮点写成整数（200.0 -> 200），其余按最短表示。"""
    if isinstance(v, bool):
        return '1' if v else '0'
    f = float(v)
    return str(int(f)) if f == int(f) and abs(f) < 1e15 else repr(f)


def encode(r):
    t = r.get('t', 'plain')
    if t == 'switch':
        return '1' if r.get('on') else '0'
    if t == 'slider':
        return num(r.get('val', 0))
    if t == 'dot':
        return r.get('col') or ''
    if t == 'audio':
        return r.get('file') or ''
    if t == 'combo':
        if r.get('multi'):
            return ''.join('1' if c else '0' for c in (r.get('checked') or []))
        return str(r.get('idx', 0))
    return None


def build(s, lang='zh', scale=100, accent='#4D7DFF'):
    lines = [HEADER, 'schema=' + fingerprint(s), 'lang=' + lang,
             'scale=' + str(scale), 'accent=' + accent]
    for pi, pg in enumerate(s['pages']):
        for bi, blk in enumerate(pg.get('blocks', [])):
            for ci, col in enumerate(blk.get('cols', [])):
                for ki, card in enumerate(col):
                    for ri, r in enumerate(card.get('rows', [])):
                        v = encode(r)
                        if v is None:
                            continue
                        lines.append(f'{pi}.{bi}.{ci}.{ki}.{ri}={v}')
    return '\n'.join(lines) + '\n'


if __name__ == '__main__':
    schema_path = sys.argv[1]
    with open(schema_path, encoding='utf-8') as f:
        s = json.load(f)
    text = build(s)
    if '--check' in sys.argv:
        with open(sys.argv[sys.argv.index('--check') + 1], encoding='utf-8') as f:
            target = f.read()
        a = text.strip().split('\n')
        b = target.replace('\r\n', '\n').strip().split('\n')
        print('fingerprint:', fingerprint(s))
        same = a == b
        print('完全一致:', same, f'(生成 {len(a)} 行 / 现有 {len(b)} 行)')
        if not same:
            for i in range(max(len(a), len(b))):
                x = a[i] if i < len(a) else '<无>'
                y = b[i] if i < len(b) else '<无>'
                if x != y:
                    print(f'  行{i + 1}: 生成={x!r} 现有={y!r}')
    elif '--write' in sys.argv:
        out = sys.argv[sys.argv.index('--write') + 1]
        with open(out, 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
        print('已写出', out, 'fingerprint=', fingerprint(s), '行数=', text.count('\n'))
    else:
        print('fingerprint:', fingerprint(s))
        print(text)