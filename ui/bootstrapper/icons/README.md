# Icon assets

The icons come from `lunatic/brand/` (see `lunatic/brand/LEEME.txt`); none of them is drawn by hand.
`32x32.png`, `128x128.png`, `128x128@2x.png`, `icon.png`, `icon.ico` and the tray icons are copies of
`lunatic/brand/windows/`. `app-icon.png` (1024x1024) and `64x64.png` are rendered from
`lunatic/brand/web/icon.svg`, and `icon.icns` is made with `npx tauri icon lunatic/brand/windows/icon.png`.
`tray-icon-macos.png` is a black silhouette on a transparent background (a macOS template image) of the
same logo.

## Web client PWA icons

`ui/web-client/public/icons/apple-touch-icon-{180,167,152}.png` and `icon-{192,512}.png` must be
full-bleed **opaque** squares with no alpha channel: iOS applies its own superellipse mask to
`apple-touch-icon-*`, and a source that still carries transparent corners lets whatever is behind the mask
show through on the home screen. `icon-maskable-512.png` is exempt: it is the logo at 80% on the brand
background, the safe zone a maskable manifest icon needs.

Regenerate them by hand after a brand change (needs ImageMagick 7, `magick`):

```bash
for s in 180 167 152; do
  magick -size ${s}x${s} xc:'#06191D' \
    \( -background none -density 1200 lunatic/brand/web/icon.svg -resize ${s}x${s} \) \
    -gravity center -composite -alpha remove -alpha off -strip \
    PNG24:ui/web-client/public/icons/apple-touch-icon-${s}.png
done
for s in 192 512; do
  magick -size ${s}x${s} xc:'#06191D' \
    \( -background none -density 1200 lunatic/brand/web/icon.svg -resize ${s}x${s} \) \
    -gravity center -composite -alpha remove -alpha off -strip \
    PNG24:ui/web-client/public/icons/icon-${s}.png
done
```

`#06191D` is the brand background. The `-alpha remove -alpha off` pair plus the `PNG24:` output prefix are
all required together: without `PNG24:`, ImageMagick may still emit a PNG colour type that carries an
(now fully opaque) alpha channel instead of dropping it, which iOS masks incorrectly the same way. Verify
the result with `node ci/scripts/verify-app-icons.mjs`, which reads each file's IHDR chunk directly and
fails on anything but colour type 2.
