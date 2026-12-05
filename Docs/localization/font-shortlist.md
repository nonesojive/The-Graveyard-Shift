# Localization font shortlist - The Graveyard Shift

Current fonts: Creepster (titles), IM Fell English (body). Researched 2026-12-01. No font files were downloaded.

## How things were verified (read this first)

- **Licence**: every candidate below is `license: "OFL"` in its `METADATA.pb` in the `google/fonts` GitHub repo (`ofl/<family>/`). SIL OFL 1.1 allows embedding in a commercial game and redistribution of the font file with the game (you may not sell the font on its own, and modified versions must not use a Reserved Font Name). No non-OFL candidates are listed.
- **File size**: TTF size in bytes from the `google/fonts` repo directory listing (GitHub contents API, metadata only). Quoted for the Regular static file, or the variable file where that is all there is. Unity needs the TTF, not the woff2 Google serves.
- **Coverage**: the evidence is Google Fonts' own subset tags. These come from `METADATA.pb` (`subsets:`) and from the subset slices that `fonts.googleapis.com/css2` actually serves (`/* cyrillic */`, `/* latin-ext */`, and so on). Google only tags a font `chinese-simplified`, `japanese`, `korean` or `cyrillic` if it meets its language-support thresholds for that script. These are the same sets the brief names: GB 2312, the JIS X 0208 kanji and kana, KS X 1001 Hangul and the Russian alphabet. I did not count glyphs in the font files, because the brief said not to download them. Two caveats:
  - The `latin-ext` slice shows the family has glyphs in the Latin Extended-A range, but I did not confirm all nine Polish letters one by one.
  - Same for CJK: the tag is the proof, not a glyph count.
  - **Before shipping, run a one-minute glyph check with fontTools or the preview page on the final TTFs**, using the test strings below.
- **Look lines** are my judgement from knowing the typefaces. I did not render them. Judge them on the preview page.
- **Creepster has no Polish.** Google serves only a `latin` slice for it. Its Latin Extended letters (Ą Ć Ę Ł Ń Ś Ź Ż, and the lowercase forms) are missing; only Ó and ó are in. Whatever Latin-ext title is chosen has to replace it in Polish, or Polish needs a fallback.
- **Size warning**: CJK fonts are 2 to 25 MB each. Gowun Batang, the Shippori family and the Noto Serif CJK families are the largest. Prefer the 3 to 6 MB ones, or subset them to the used strings in Unity (static TMP atlas) if build size matters.

Test strings for the glyph check:

- Polish: `ĄĆĘŁŃÓŚŹŻ ąćęłńóśźż`
- Russian: `АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ абвгдеёжзийклмнопрстуфхцчшщъыьэюя`
- Chinese, Japanese and Korean: use the real localized string tables.

---

## 1. Cyrillic (Russian)

### Title

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Rubik Wet Paint | OFL 1.1 | CSS2 serves `cyrillic`, `cyrillic-ext`, `latin-ext`, `latin` slices. METADATA subsets: cyrillic, cyrillic-ext, latin, latin-ext. The Cyrillic and Latin-ext slices cover Ёё and Polish. | Chunky rounded sans with dripping paint. It is the closest Creepster-style drip with Cyrillic. Cute rather than gory, which suits cutesy-grim. High impact at title size. | 443 KB | `family=Rubik+Wet+Paint` |
| Rubik Distressed | OFL 1.1 | Same Rubik slices (cyrillic, cyrillic-ext, latin-ext, latin). | The same Rubik skeleton, worn and scratched. It reads as "ancient and rotted". Clean enough for short titles, fussy beyond about 3 words. | 893 KB | `family=Rubik+Distressed` |
| Rubik Burned | OFL 1.1 | Same Rubik slices. | Charred, scorched edges on the Rubik shapes. A good fallback if the drip is too jokey. Impact is good, finer than Wet Paint. | 605 KB | `family=Rubik+Burned` |
| Ruslan Display | OFL 1.1 | CSS2 serves `cyrillic`, `latin-ext`, `latin`. A Cyrillic-first design (Russian designer). | Spiky, art-nouveau and gothic-flavoured display caps. Spooky and unusual, and it has real character. Weaker at small sizes, so titles only. | 55 KB | `family=Ruslan+Display` |

**Recommended: Rubik Wet Paint.** It is the only Cyrillic option with a true drip, it is a close sibling of Creepster's role, and it also covers Polish, so one family can serve two slots.

### Body

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| EB Garamond | OFL 1.1 | CSS2 serves `cyrillic`, `cyrillic-ext`, `greek`, `latin-ext`, `latin`, `vietnamese`. A full Cyrillic design. | Classical 16th-17th century Garamond revival, the closest relative of IM Fell's old-style feel. Very readable at small sizes. Variable font (wght 400-800). | 851 KB (variable) | `family=EB+Garamond` |
| Old Standard TT | OFL 1.1 | CSS2 serves `cyrillic`, `cyrillic-ext`, `latin-ext`, `latin`, `vietnamese`. A Cyrillic-first design. | A 19th-century "scholarly" Modern face that looks like an old Russian book. A small file with Regular, Italic and Bold. Reads well at small sizes, a bit stiff. | 250 KB (Regular) | `family=Old+Standard+TT` |
| Kurale | OFL 1.1 | CSS2 serves `cyrillic`, `cyrillic-ext`, `latin-ext`, `latin`. | Quirky old-style serif with a handmade feel, closer to a storybook. Slightly eccentric, but fine at menu sizes. | 265 KB | `family=Kurale` |
| Lora | OFL 1.1 | CSS2 serves `cyrillic`, `cyrillic-ext`, `latin-ext`, `latin`, `vietnamese`. | Modern brushed-curve serif, safe and very legible, a bit too clean for the mood. Variable. | 212 KB | `family=Lora` |

**Recommended: EB Garamond.** It has the same historical-print DNA as IM Fell and is excellent at small sizes. Use Old Standard TT if the 850 KB variable file is too heavy.

---

## 2. Simplified Chinese

Google tags all of these `chinese-simplified`. The tag is Google's GB 2312-level support, not a glyph count from me.

### Title

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Zhi Mang Xing (志莽行书) | OFL 1.1 | METADATA subsets: chinese-simplified, latin. 93-101 CSS slices served for this class of CJK font. | Fast, ragged semi-cursive brush. The most "scratched on a gravestone in a hurry" of the set. Strong impact, and cursive strokes can lose legibility below about 24 px. | 4.1 MB | `family=Zhi+Mang+Xing` |
| ZCOOL QingKe HuangYou (站酷庆科黄油体) | OFL 1.1 | METADATA subsets: chinese-simplified, latin. | Chunky, rounded, "butter" display. Cute and heavy. It supplies the cutesy half of cutesy-grim, with high impact. | 8.3 MB | `family=ZCOOL+QingKe+HuangYou` |
| ZCOOL KuaiLe (站酷快乐体) | OFL 1.1 | METADATA subsets: chinese-simplified, latin. | Rounded, bouncy, playful. Cute without menace, but it is the smallest file. The least certain on full GB 2312 glyph count (it is small for a full set), so check it on the final file. | 1.5 MB | `family=ZCOOL+KuaiLe` |

**Recommended: Zhi Mang Xing.** It is the only Chinese display font here with a genuinely rough, grim, hand-brushed edge, and it pairs well with a cute low-poly world.

### Body

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| ZCOOL XiaoWei (站酷小薇体) | OFL 1.1 | METADATA subsets: chinese-simplified, latin. | Songti-style serif with a slight calligraphic flavour, a bit old-book. Readable at menu sizes, and the nearest old-style analogue. | 6.3 MB | `family=ZCOOL+XiaoWei` |
| Ma Shan Zheng (马善政毛笔楷书) | OFL 1.1 | METADATA subsets: chinese-simplified, latin. | Regular-script brush (kaishu). Elegant and handmade. Fine for short labels, harder for long newsletter paragraphs. | 5.9 MB | `family=Ma+Shan+Zheng` |
| Noto Serif SC | OFL 1.1 | METADATA subsets: chinese-simplified, cyrillic, latin, latin-ext, vietnamese. CSS2 serves 101 slices, which is the full Simplified Chinese set. | The safest and most readable. Neutral Songti. Big variable file (wght 200-900). No old-style mood, but the best choice for a long newsletter. | 25.1 MB (variable) | `family=Noto+Serif+SC` |

**Recommended: ZCOOL XiaoWei.** It reads as a serif old-book face at menu sizes with some character. Noto Serif SC is the fallback for long text, at 4x the size.

---

## 3. Japanese

Google tags all of these `japanese`. As above, the tag is Google's JIS X 0208-level support, not a glyph count from me.

### Title

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Reggae One (レゲエワン) | OFL 1.1 | METADATA subsets: cyrillic, japanese, latin, latin-ext. | Heavy, brushy, roughly cut caps with a pop-reggae-poster feel. The strongest "Creepster role" impact in the set, and it is a display face. | 2.2 MB | `family=Reggae+One` |
| Potta One (ポッタワン) | OFL 1.1 | METADATA subsets: japanese, latin, latin-ext, vietnamese. | Fat brush-pop display with dribbly ink. Cute and bold, less menacing. | 4.9 MB | `family=Potta+One` |
| Zen Antique (ゼン アンチック) | OFL 1.1 | METADATA subsets: cyrillic, greek, japanese, latin, latin-ext. | Antique "Fukkoku" mincho, with an old woodblock-print look. Eerie and elegant, and heavy enough for titles. | 5.5 MB | `family=Zen+Antique` |
| Dela Gothic One | OFL 1.1 | METADATA subsets: cyrillic, greek, japanese, latin, latin-ext, vietnamese. | Ultra-heavy, comic gothic. Great impact but more "anime logo" than horror. | 2.5 MB | `family=Dela+Gothic+One` |

**Recommended: Reggae One.** It is a strong, rough-edged display face at a modest size (2.2 MB) that also covers Cyrillic as a bonus. Zen Antique is the pick if a more graveyard-engraved mood is wanted.

### Body

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Zen Old Mincho | OFL 1.1 | METADATA subsets: cyrillic, greek, japanese, latin, latin-ext. 5 static weights. | Soft, old-style Mincho with a classic printed-book feel. Good at small sizes, and the closest analogue to IM Fell. | 5.4 MB (Regular) | `family=Zen+Old+Mincho` |
| Shippori Mincho | OFL 1.1 | METADATA subsets: japanese, latin, latin-ext. 5 weights. | Elegant, literary Mincho, very readable. Heavier file. | 8.7 MB (Regular) | `family=Shippori+Mincho` |
| Kaisei Tokumin | OFL 1.1 | METADATA subsets: cyrillic, japanese, latin, latin-ext. 4 weights. | Brush-influenced Mincho with a slightly warm hand. Readable with character. | 4.6 MB (Regular) | `family=Kaisei+Tokumin` |
| Yuji Syuku | OFL 1.1 | METADATA subsets: cyrillic, japanese, latin, latin-ext. | Calligraphic Mincho in a gentle hand. Best for a few lines at a time, a little fine for tiny buttons. | 8.4 MB | `family=Yuji+Syuku` |

**Recommended: Zen Old Mincho.** It is a readable old-book Mincho, mid-sized for CJK, and available in several weights.

---

## 4. Korean

Google tags all of these `korean`. As above, the tag is Google's KS X 1001-level support (2,350 Hangul), not a glyph count from me.

### Title

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Gugi (구기) | OFL 1.1 | METADATA subsets: korean, latin. | Quirky, bold, slightly wobbly outlined letters. Playful, with a creepy-cute edge. Great impact and small enough for a CJK font. | 991 KB | `family=Gugi` |
| Black Han Sans (검은고딕) | OFL 1.1 | METADATA subsets: korean, latin. | Very heavy, condensed poster gothic. Huge impact but little spooky character. | 998 KB | `family=Black+Han+Sans` |
| East Sea Dokdo (동해독도) | OFL 1.1 | METADATA subsets: korean, latin. | Rough, fast marker-brush scrawl. Most "hand-scratched" of the set. Legible for titles at large size. | 3.2 MB | `family=East+Sea+Dokdo` |
| Yeon Sung (연성) | OFL 1.1 | METADATA subsets: korean, latin. | Slightly eerie, loose hand-drawn display with a ghost-story feel. | 2.5 MB | `family=Yeon+Sung` |

**Recommended: Gugi.** It is the best mix of playful and creepy at under 1 MB, and has good title impact. East Sea Dokdo is the pick if a rougher brush is wanted.

### Body

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Nanum Myeongjo | OFL 1.1 | METADATA subsets: korean, latin. Regular, Bold, ExtraBold. | A classic Myeongjo serif, neutral and highly readable at small sizes. | 3.1 MB (Regular) | `family=Nanum+Myeongjo` |
| Gowun Batang | OFL 1.1 | METADATA subsets: korean, latin, latin-ext, vietnamese. Regular and Bold. | Warm, bookish Batang with a gentle hand. A nice old-book tone, but heavy. | 8.4 MB (Regular) | `family=Gowun+Batang` |
| Hahmlet | OFL 1.1 | METADATA subsets: korean, latin, latin-ext, vietnamese. Variable weight. | A modern serif with soft shapes. Clean, with less old-style mood. | 3.6 MB (variable) | `family=Hahmlet` |
| Song Myung (송명) | OFL 1.1 | METADATA subsets: korean, menu only (no Latin glyphs, so Latin must fall back to IM Fell). | Flared, calligraphic Myeongjo, distinctive and pretty. It has no Latin glyphs, so mixed Korean and Latin text falls back. | 2.0 MB | `family=Song+Myung` |

**Recommended: Nanum Myeongjo.** It is the safe, legible old-style serif at roughly a third the size of Gowun Batang. Use Gowun Batang if more charm is wanted and the extra 5 MB is acceptable.

---

## 5. Latin Extended (Polish) - title only

Reminder: Creepster itself lacks Ą Ć Ę Ł Ń Ś Ź Ż, so this slot replaces it for Polish. IM Fell English handles the body.

| Font | Licence | Coverage verified how | Look | File size | Google Fonts family param |
|---|---|---|---|---|---|
| Rubik Wet Paint | OFL 1.1 | CSS2 serves `latin-ext` and `latin` slices. METADATA includes latin-ext. | Chunky dripping paint. A close Creepster relative, and cute. It is the same family as the Cyrillic title pick. | 443 KB | `family=Rubik+Wet+Paint` |
| Butcherman | OFL 1.1 | CSS2 serves `latin-ext` and `latin`. | Dripping-blood slab letters. Creepster's nearest classic cousin, a bit more gore. Good impact. | 66 KB | `family=Butcherman` |
| Eater | OFL 1.1 | CSS2 serves `latin-ext` and `latin`. | Dark rough-cut, horror-poster lettering. Cute enough when large, with high impact. | 84 KB | `family=Eater` |
| Nosifer | OFL 1.1 | CSS2 serves `latin-ext` and `latin`. | Dripping, glowing-blood display. Very heavy and a bit hard to read, so best for one or two words. | 43 KB | `family=Nosifer` |
| Jolly Lodger | OFL 1.1 | CSS2 serves `latin-ext` and `latin`. | Spindly Halloween hand-lettering, gentle and cutesy. Lower impact, so a good option if the rest of the set looks heavy. | 40 KB | `family=Jolly+Lodger` |

**Recommended: Rubik Wet Paint.** It carries the drip of Creepster, keeps the cutesy-grim tone, and one family then serves both Polish and Russian titles. Butcherman is the closer Creepster analogue if you want it to feel more gory.

---

## Recommended picks at a glance

| Slot | Title | Body |
|---|---|---|
| Cyrillic | Rubik Wet Paint | EB Garamond |
| Simplified Chinese | Zhi Mang Xing | ZCOOL XiaoWei |
| Japanese | Reggae One | Zen Old Mincho |
| Korean | Gugi | Nanum Myeongjo |
| Latin Extended (Polish) | Rubik Wet Paint | (IM Fell English) |

## Preview page CSS (one request)

`https://fonts.googleapis.com/css2?family=Rubik+Wet+Paint&family=Butcherman&family=Eater&family=EB+Garamond&family=Old+Standard+TT&family=Zhi+Mang+Xing&family=ZCOOL+QingKe+HuangYou&family=ZCOOL+XiaoWei&family=Reggae+One&family=Zen+Antique&family=Zen+Old+Mincho&family=Gugi&family=East+Sea+Dokdo&family=Nanum+Myeongjo&display=swap`

The TTFs live at `https://github.com/google/fonts/tree/main/ofl/<lowercasefamilyname>` (for example `ofl/rubikwetpaint`, `ofl/zhimangxing`).
