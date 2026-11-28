from shapely.geometry import Point, box
from shapely.ops import unary_union
def _path(geom):
    polys = getattr(geom, 'geoms', [geom])
    d = []
    for p in polys:
        for ring in [p.exterior] + list(p.interiors):
            pts = list(ring.coords)
            d.append('M' + ' L'.join(f'{x:.2f} {y:.2f}' for x, y in pts[:-1]) + ' Z')
    return ' '.join(d)
_moon = Point(50, 52).buffer(31, 128).difference(Point(63, 41).buffer(25, 128))
_moon = _moon.difference(unary_union([box(47.5, 0, 52.5, 100), box(0, 49.5, 100, 54.5)]))
_q = box(0, 54.5, 47.5, 100)
LIT_D = _path(_moon.difference(_q))
AMB_D = _path(_moon.intersection(_q))
def _star(x, y, s):
    p = [(x, y-s), (x+s*0.28, y-s*0.28), (x+s, y), (x+s*0.28, y+s*0.28), (x, y+s), (x-s*0.28, y+s*0.28), (x-s, y), (x-s*0.28, y-s*0.28)]
    return 'M' + ' L'.join(f'{a:.2f} {b:.2f}' for a, b in p) + ' Z'
STAR_D = _star(76, 22, 7)
def logo_inner(lit='#2dd4bf', amb='#fbbf24', starc=None):
    return f'<path d="{LIT_D}" fill="{lit}"/><path d="{AMB_D}" fill="{amb}"/><path d="{STAR_D}" fill="{starc or amb}"/>'
def logo_svg(size=None, tile=True, bg='#06191d', lit='#2dd4bf', amb='#fbbf24', starc=None, radius=22, box=None):
    w = f' width="{size}" height="{size}"' if size else ''
    t = f'<rect width="100" height="100" rx="{radius}" fill="{bg}"/>' if tile else ''
    inner = logo_inner(lit, amb, starc)
    if box:
        s = box/100; o = (100-box)/2
        inner = f'<g transform="translate({o} {o}) scale({s})">{inner}</g>'
    return f'<svg xmlns="http://www.w3.org/2000/svg"{w} viewBox="0 0 100 100">{t}{inner}</svg>'
