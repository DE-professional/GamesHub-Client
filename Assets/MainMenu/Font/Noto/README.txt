Noto fonts, used as TextMesh Pro fallbacks for the Rubik font assets: they draw the characters
Rubik lacks (Greek, Vietnamese, extended Latin, symbols such as ★ ♥ ♪ ① →) in Steam game names
and descriptions in Price Is Nice.

- NotoSans-Black.ttf          fallback for Rubik-Black SDF (display text)
- NotoSans-Regular.ttf        fallback for Rubik-VariableFont_wght SDF (body text)
- NotoSansSymbols-Regular.ttf, NotoSansSymbols2-Regular.ttf: fallbacks for both

Source: https://github.com/notofonts/notofonts.github.io (hinted TTF), downloaded 2026-12-08.
License: SIL Open Font License 1.1, see OFL.txt.
Chinese, Japanese and Korean are deliberately not covered (5-10 MB per language on WebGL); the
server skips games whose listing is mostly in those scripts.
