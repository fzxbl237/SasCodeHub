# SasCodeHub promo film — design identity (source of truth for the composition)

## Style Prompt
"Soft violet studio": the real SasCodeHub app UI (bright paper-white cards on a near-white
canvas, violet #7747FF brand tile with a white `</>` mark) is presented on a deep,
violet-tinted ink stage. Each scene is a calm, editorial product vignette: generous
margins, one bold serif/sans statement per scene, the app window floating in a soft
violet pool of light, and legible dark-glass callout pills for the details that matter.
Motion is confident and fluid (expo/power eases, soft blur clears, push slides, one zoom
through into the closing brand card). No neon, no rainbow gradients, no glassmorphism
everywhere — dark glass is reserved for callouts only.

## Colors
- ground ink:      #0E0C16 (stage), #15121F (scene panels), #1C1730 (raised / glass)
- paper:           #F5F1FF (headlines on dark), #A9A3BF (secondary text on dark), #77718F (muted labels)
- accent:          #7747FF (brand violet), #9C7DFF (accent bright), #CDBDFF (accent soft text)
- light-theme neutrals: #FCFCFC page, #17151F ink, #6B6878 secondary
- data hues (from in-app charts, used only as tiny indicators): coral #E4544A, teal #17A58F, gold #F0A83A, blue #5B7CFA
- hairlines:       rgba(245,241,255,0.10)

## Typography
- Display / emotional statements: "Noto Serif SC" 900 (hero lines, closing tagline)
- Product headings & UI copy: "Noto Sans SC" 700/900 for headings, 400/500 for body
- Mono labels, indices, code-flavored micro copy: "Cascadia Mono" (600/400), uppercase tracking 0.14em
- Numerals: tabular (Cascadia Mono / Noto Sans SC tabular)

## Motion Rules
- Scene entrances use gsap.from(); exits are handled only by scene transitions (final scene may fade out).
- Transitions: S1→S2 blur crossfade; S2→S3 push slide; S3→S4 zoom-out reveal; S4→S5 blur crossfade;
  S5→S6 vertical push; S6→S7 focus pull; S7→S8 zoom through.
- Eases are varied per scene (expo.out, power3.out, power2.out, back.out, sine.inOut); durations 0.3–1.1s.
- Ambient decor (glows, ghost mono tokens, dot grid) drifts slowly with finite yoyo repeats.
- Persistent HUD: brand tile + wordmark top-left, chapter index top-right, 3px progress line bottom.

## What NOT to Do
- No gradient-filled text, no left accent stripes on cards, no neon cyan-on-black.
- No pure #000 or #fff; no full-screen linear gradients on dark (banding) — use radial glows.
- No card grids of identical cards; callout pills exist only where a feature is being named.
- No exit animations on scene content before a transition; no CSS keyframe loops; no Math.random()/Date.now().
- Do not show fabricated app UI: every screenshot is the real running SasCodeHub app.
