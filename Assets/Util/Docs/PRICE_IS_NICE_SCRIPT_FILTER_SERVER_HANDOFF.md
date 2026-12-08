# Handoff: Price Is Nice skips games the client can't display (server side)

For a Claude instance working in the GamesHub **server** repository. Written December 8, 2026. This
is a small addition to the Price Is Nice selection rules in `docs/price-is-nice-puzzle.md`
(section "Selection rules"), on top of the three-games-a-day change.

## Why

The Unity client draws text with Rubik, plus Noto Sans and Noto Sans Symbols as fallbacks. Together
they cover:

- **Scripts:** Latin (including Vietnamese and extended Latin), Greek and Cyrillic.
- **Symbols:** common ones such as ★ ♥ ♪ ① → ✓ ™.

They don't cover:

- **Writing systems:** Chinese, Japanese, Korean, Thai, Arabic, Hebrew, Devanagari or any other
  script.
- **Emoji:** TextMesh Pro can't draw color emoji.
- **Fullwidth Latin** (`ＡＢＣ`, U+FF00–FFEF).

Any of these characters shows as a box. Adding fonts for Chinese, Japanese and Korean would cost
5–10 MB per language in the WebGL download, so it was decided not to.

Games whose Steam listing is only in such a script are also unplayable in practice: the player
guesses from the name, the screenshots and the short description, and most players can't read
those. For example, a game named `選んで！打って！！クイズ4択タイピング` was picked recently, and
both its name and its description showed as boxes.

## The rule

Add one more selection rule. A candidate passes only if **both** of these hold. Use Unicode property
escapes (`/u` regexes) and test the trimmed, entity-decoded strings, the same ones that get stored.

1. **Name:**
   - every letter (`\p{L}`) is in `\p{Script=Latin}`, `\p{Script=Greek}` or `\p{Script=Cyrillic}`;
   - and there are no fullwidth or halfwidth forms (`[\u{FF00}-\u{FFEF}]`);
   - and no emoji (`\p{Extended_Pictographic}`).

   Digits, punctuation and symbols are fine: the fonts cover the common ones, and a rare missing
   symbol is only one box.
2. **Short description:** at least 95% of its letters (`\p{L}`) are Latin, Greek or Cyrillic. Count
   letters only, not spaces, digits or punctuation. An empty description passes (as today).
   - This allows an English description that quotes a few foreign words or a title in another
     script.
   - It rejects a description that is mostly in another script.

A failed check means "no usable listing", the same as the existing rules. The candidate is skipped
and the next one is tried.

Example check (adapt it to the codebase's style):

```ts
const DRAWABLE_LETTER = /[\p{Script=Latin}\p{Script=Greek}\p{Script=Cyrillic}]/u;
const LETTER = /\p{L}/gu;

function nameIsDrawable(name: string): boolean {
  if (/[\u{FF00}-\u{FFEF}]/u.test(name) || /\p{Extended_Pictographic}/u.test(name)) return false;
  return (name.match(LETTER) ?? []).every((ch) => DRAWABLE_LETTER.test(ch));
}

function descriptionIsDrawable(text: string): boolean {
  const letters = text.match(LETTER) ?? [];
  if (letters.length === 0) return true;
  const drawable = letters.filter((ch) => DRAWABLE_LETTER.test(ch)).length;
  return drawable / letters.length >= 0.95;
}
```

## Notes

- **Stored games aren't changed.** Rows are write-once, and the rule only applies to new picks.
  Dates that already have a failing game keep it. That's acceptable: the client's fallback fonts
  don't change that.
- **Candidate budget:** this rejects some extra candidates. Steam's catalog is mostly
  English-listed, so the existing budget should still be enough. If picks start failing with "no
  suitable game", say so.
- **Unit tests:** add them next to the other selection-rule tests, if there are any. Cover at least:
  - `Portal 2` → pass;
  - `Pokémon-like Ünïcödé Ελληνικά Кириллица` → pass;
  - `Space ★ Racer ♥` → pass;
  - `選んで！打って！！クイズ4択タイピング` → fail;
  - `ＦＵＬＬＷＩＤＴＨ` → fail;
  - `Cool Game 🎮` → fail;
  - an English description with one quoted Japanese word → pass;
  - a Japanese description → fail.
- **Docs:** add the rule to "Selection rules" in `docs/price-is-nice-puzzle.md`. Record the decision
  in `PROJECT_CONTEXT.md`: no CJK fonts in the client for size reasons, so the server filters
  instead.

## Report back

When done, say what the final rule and threshold are, and whether picks still succeed reliably.
