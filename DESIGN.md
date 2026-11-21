---
version: alpha
name: Wizard-Launcher-design
description: |
  A monochrome dark launcher UI for Space Station 14 built on a deep black canvas (`#000000`) covered by a field of white interactive stars. There is no second color system: surfaces are near-black glass (`#0B0B0D` / `#111114`) with 1px white hairlines at 8% and 16%, text is a three-step gray ladder ending at `#F2F2F2`, and the only accents are three muted status colors (online green, warning gold, error red). Typography is Geist with Geist Mono for numbers, addresses, and HWIDs. Components are glass panels, pill chips, and a search field; motion is a soft starfield parallax that reacts to the cursor. One monochrome look, short voice, no CAPS, no slogans.

colors:
  bg-base: "#000000"
  bg-surface: "#0B0B0D"
  bg-raised: "#111114"
  line-hairline: "rgba(255,255,255,0.08)"
  line-strong: "rgba(255,255,255,0.16)"
  text-primary: "#F2F2F2"
  text-secondary: "#8A8A90"
  text-tertiary: "#55555C"
  accent-neutral: "#F2F2F2"
  accent-ice: "#E8EEF9"
  status-online: "#7BE0A3"
  status-warning: "#E0C37B"
  status-error: "#E08A8A"

typography:
  display-xl:
    fontFamily: Geist
    fontSize: 84px
    fontWeight: 500
    lineHeight: 0.98
    letterSpacing: -0.05em
  heading-1:
    fontFamily: Geist
    fontSize: 40px
    fontWeight: 500
    lineHeight: 1.05
    letterSpacing: -0.035em
  heading-2:
    fontFamily: Geist
    fontSize: 24px
    fontWeight: 500
    lineHeight: 1.2
    letterSpacing: -0.02em
  title-md:
    fontFamily: Geist
    fontSize: 15px
    fontWeight: 500
    lineHeight: 1.3
    letterSpacing: -0.01em
  body-md:
    fontFamily: Geist
    fontSize: 15px
    fontWeight: 400
    lineHeight: 1.5
    letterSpacing: -0.005em
  small-md:
    fontFamily: Geist
    fontSize: 13px
    fontWeight: 400
    lineHeight: 1.45
    letterSpacing: 0
  mono-md:
    fontFamily: Geist Mono
    fontSize: 11px
    fontWeight: 400
    lineHeight: 1.4
    letterSpacing: 0.02em
  eyebrow-md:
    fontFamily: Geist Mono
    fontSize: 10px
    fontWeight: 500
    lineHeight: 1.2
    letterSpacing: 0.22em

rounded:
  sm: 12px
  md: 16px
  lg: 24px
  full: 9999px

spacing:
  xs: 4px
  sm: 8px
  md: 12px
  lg: 16px
  xl: 24px
  xxl: 32px
  "3xl": 48px
  "4xl": 64px
  section: 96px

components:
  starfield:
    description: "Full-canvas background of many white stars on `bg-base`; soft reaction to the cursor (parallax, no color). Implemented by WizardStarfield.tsx. Present on every screen and every overlay."
    stars: "white (#F2F2F2 at varying opacity), no nebulae, no colored glow"
  glass-panel:
    backgroundColor: "{colors.bg-surface}"
    border: "1px solid {colors.line-hairline}"
    textColor: "{colors.text-primary}"
    typography: "{typography.body-md}"
    rounded: "{rounded.md}"
    description: "Base surface for cards, lists, and overlays. Raised variant uses `bg-raised` and `line-strong`."
  button-primary:
    backgroundColor: "{colors.bg-raised}"
    border: "1px solid {colors.line-strong}"
    textColor: "{colors.text-primary}"
    typography: "{typography.title-md}"
    rounded: "{rounded.sm}"
    padding: 12px 24px
    description: "Primary action (e.g. 'Запустить →'). Glass fill, no gradient, no glow. One action per area."
  button-quiet:
    backgroundColor: "transparent"
    textColor: "{colors.text-secondary}"
    typography: "{typography.title-md}"
    rounded: "{rounded.sm}"
    description: "Secondary action (e.g. 'Проверить'). Hover raises to text-primary."
  chip-pill:
    backgroundColor: "{colors.bg-surface}"
    border: "1px solid {colors.line-hairline}"
    textColor: "{colors.text-secondary}"
    typography: "{typography.mono-md}"
    rounded: "{rounded.full}"
    padding: 4px 12px
    description: "Pill chips for filters and states: 'RP: любой', '18+', 'ВОШЁЛ'. Mono type, uppercase allowed only for short state labels."
  search-input:
    backgroundColor: "{colors.bg-surface}"
    border: "1px solid {colors.line-hairline}"
    textColor: "{colors.text-primary}"
    placeholderColor: "{colors.text-tertiary}"
    typography: "{typography.body-md}"
    icon: "⌕ in {colors.text-tertiary}"
    rounded: "{rounded.md}"
    padding: 12px 16px
    height: 44px
    description: "Server search — the centerpiece of the Home screen ('Поиск сервера'). Focused: border becomes line-strong."
  mono-value:
    typography: "{typography.mono-md}"
    textColor: "{colors.text-secondary}"
    description: "All numbers, addresses (ss14s://…), versions (1.00), and HWIDs are Geist Mono."
  tab-strip:
    backgroundColor: "transparent"
    textColor: "{colors.text-secondary}"
    typography: "{typography.title-md}"
    activeTextColor: "{colors.text-primary}"
    description: "Header = brand + five tabs (Дом, Серверы, Аккаунты, Хабы, Настройки) + who (OP). Design decision (02.11, overrides the storyboard frames): no IP address and no window counter in the header — the frames show them, but the final UI drops them."
---

<!-- layer: design | responsibility: design system source of truth — tokens, components and rules; front-matter must stay first -->

## Overview

Wizard Launcher is a monochrome dark UI for Space Station 14: a deep black canvas covered by a field of white interactive stars, with only the actions a player actually needs. The entire system is one color temperature — near-black glass surfaces, white text, 1px hairlines — and one type system (Geist + Geist Mono). The tagline from the design file: **«Глубокий чёрный фон. Белые интерактивные звёзды. Только нужные действия.»**

The scope is fixed by the design: **5 screens** (Дом, Серверы, Аккаунты, Хабы, Настройки), **5 overlays** (Добавить аккаунт, Выбор аккаунта, HWID, Прокси, Токен), **1 design system**. The visual identity is the starfield itself: many small white stars on pure black, with a soft parallax reaction to the cursor and no color anywhere in the background.

**Key Characteristics:**
- Pure black `#000000` base with a dense white starfield on every screen — the background is the brand
- 3-step surface ladder: `bg-base` → `bg-surface` (#0B0B0D) → `bg-raised` (#111114); depth is surface step + hairline, never shadow
- Text ladder `#F2F2F2` / `#8A8A90` / `#55555C`; the only hues in the whole system are three muted status colors
- Geist everywhere; Geist Mono (11px) for every number, address, version, and HWID
- Radii only 12 / 16 / 24 px (+ full for pills); borders only 1px hairline (8%) or strong (16%)
- Home is a small GIF logo + one search field — no headings, slogans, stats, or hints
- Short voice, no CAPS, one monochrome look — no color pickers, no warmth, no memes

## Colors

### Background
- **BG / Base** (`{colors.bg-base}` — `#000000`): the pure black canvas. Every screen and overlay starts here; the starfield renders on top of it.
- **BG / Surface** (`{colors.bg-surface}` — `#0B0B0D`): default panel/card fill (glass look comes from this near-black + 1px hairline over the stars).
- **BG / Raised** (`{colors.bg-raised}` — `#111114`): elevated elements — primary buttons, focused inputs, hover states.

### Lines
- **Line / Hairline** (`{colors.line-hairline}` — `rgba(255,255,255,0.08)`): the default 1px border for panels, chips, inputs, and separators.
- **Line / Strong** (`{colors.line-strong}` — `rgba(255,255,255,0.16)`): emphasized borders — focused input, active tab underline, primary button edge.

### Text
- **Text / Primary** (`{colors.text-primary}` — `#F2F2F2`): headings, primary button labels, input values.
- **Text / Secondary** (`{colors.text-secondary}` — `#8A8A90`): default body text, inactive tabs, chip labels.
- **Text / Tertiary** (`{colors.text-tertiary}` — `#55555C`): placeholders, disabled, lowest-emphasis metadata.

### Accent & Status
- **Accent / Neutral** (`{colors.accent-neutral}` — `#F2F2F2`): the design rules define the accent as neutral white — primary actions are not colored, they are brighter glass.
- **Accent / Ice** (`{colors.accent-ice}` — `#E8EEF9`): the project's style-token accent (a faint cool white). Decision (02.11): **Neutral #F2F2F2 is the primary accent** (all main actions), **Ice #E8EEF9 is reserved for subtle highlights only** — focus rings, hover highlights on the starfield. Never Ice for primary actions.
- **Status / Online** (`{colors.status-online}` — `#7BE0A3`): muted green — server online, success.
- **Status / Warning** (`{colors.status-warning}` — `#E0C37B`): muted gold — warnings, pending.
- **Status / Error** (`{colors.status-error}` — `#E08A8A`): muted red — errors, destructive confirmation.

The three status colors are the **only** hues in the system. They are desaturated on purpose so they read as state, not decoration.

## Typography

### Font Family
**Geist** carries all UI text; **Geist Mono** carries every machine-readable value (numbers, `ss14s://` addresses, versions, HWIDs). Both support Cyrillic — all UI copy is Russian. There is no third family, no serif, no display face in regular use.

### Hierarchy

| Token | Size | Weight | Line Height | Letter Spacing | Use |
|---|---|---|---|---|---|
| `{typography.display-xl}` | 84px | 500 | 0.98 | −0.05em | Display — **not used on Home**, reserved for special moments |
| `{typography.heading-1}` | 40px | 500 | 1.05 | −0.035em | Screen titles («Серверы», «Аккаунты») — no slogans attached |
| `{typography.heading-2}` | 24px | 500 | 1.2 | −0.02em | Section titles inside a screen |
| `{typography.title-md}` | 15px | 500 | 1.3 | −0.01em | Button labels, tab labels, list titles |
| `{typography.body-md}` | 15px | 400 | 1.5 | −0.005em | Default copy, search input, descriptions |
| `{typography.small-md}` | 13px | 400 | 1.45 | 0 | Secondary copy, list metadata |
| `{typography.mono-md}` | 11px | 400 | 1.4 | +0.02em | Numbers, addresses, versions, HWIDs |
| `{typography.eyebrow-md}` | 10px | 500 | 1.2 | +0.22em | Mono eyebrows/labels above sections (wide tracking) |

### Principles
Weight is almost never used for emphasis — hierarchy comes from size and the gray ladder. Tracking tightens as size grows (−5% at display, −0.5% at body) and goes positive in mono. Uppercase appears only in short state labels and mono eyebrows; sentences never go CAPS.

## Layout

### Spacing System
- **Scale:** 4 → 96 px on an 8px base step: `{spacing.xs}` 4 · `{spacing.sm}` 8 · `{spacing.md}` 12 · `{spacing.lg}` 16 · `{spacing.xl}` 24 · `{spacing.xxl}` 32 · `{spacing.3xl}` 48 · `{spacing.4xl}` 64 · `{spacing.section}` 96.
- The 4px step is the only sub-base value, used inside dense rows (chips, tight lists).
- `{spacing.section}` (96px) separates major blocks on long screens; screens themselves are app-like (tabs on top, content below), not marketing-style.

### Structure
- **Tabs stay on top** on every screen: Дом · Серверы · Аккаунты · Хабы · Настройки.
- **No header chrome:** no IP address, no window counter, no avatar, no launcher name in the header.
- **Home = one search field** (with a small GIF logo). Nothing else.
- **Overlays** (O1–O5) are glass panels centered over the starfield, built from the same components.

## Elevation & Depth

| Level | Treatment | Use |
|---|---|---|
| 0 — Base | `bg-base` #000000 + starfield | Page background, tab strip area |
| 1 — Surface | `bg-surface` #0B0B0D + 1px hairline 8% | Default panels, chips, inputs |
| 2 — Raised | `bg-raised` #111114 + 1px strong 16% | Primary buttons, focused inputs, active elements |

There are **no drop shadows and no gradients**. Depth is a two-step surface ladder plus the hairline/strong border distinction. The glass look is the near-black fill letting the starfield hint through.

## Shapes

| Token | Value | Use |
|---|---|---|
| `{rounded.sm}` | 12px | Buttons, small interactive elements |
| `{rounded.md}` | 16px | Panels, inputs, cards — the default radius |
| `{rounded.lg}` | 24px | Large overlay panels, hero containers |
| `{rounded.full}` | 9999px | Pill chips only |

Borders are always 1px: `line-hairline` (8%) by default, `line-strong` (16%) when the element is active or focused.

## Components

- **`starfield`** — the background system. Many white stars on pure black, soft parallax that reacts to the cursor, **no color** (no nebulae, no colored glow). Implemented in `WizardStarfield.tsx`; present on all screens and overlays; must respect `prefers-reduced-motion`.
- **`glass-panel`** — the base card. `bg-surface` fill, 1px hairline border, 16px radius. Raised variant: `bg-raised` + strong border.
- **`button-primary`** — the single main action («Запустить →»). `bg-raised` glass, strong border, white label, 12px radius. One per area; never two primaries.
- **`button-quiet`** — secondary action («Проверить»). Transparent, secondary text, brightens on hover.
- **`chip-pill`** — filters and states («RP: любой», «18+», «ВОШЁЛ»). Pill radius, hairline border, mono 11px label.
- **`search-input`** — the Home centerpiece («Поиск сервера», icon ⌕). Glass, 16px radius, 44px tall; focused state raises border to strong.
- **`mono-value`** — any number/address/version/HWID renders in Geist Mono 11px, secondary color.
- **`tab-strip`** — five tabs, transparent, top of every screen. Active tab: primary text + strong underline.

## Motion

| Transition | Duration / Easing | Notes |
|---|---|---|
| List/item appearance | 180ms · ease-out | Staggered item reveals |
| Button hover | 120ms · ease-out | Color/border only, no scale |
| Screen change — stars | 240ms · spring | Soft parallax following the cursor, no color shift |

The starfield reaction is the signature motion. It must stay subtle and monochrome, and every transition must fall back to a static starfield under `prefers-reduced-motion`.

## Voice

- Short, to the point, **no CAPS** (uppercase only in short state labels and mono eyebrows).
- One monochrome look. No color choice, no warmth, no memes, no built-in VPN, no plugins. Brightness stays.
- Home copy: none beyond the search field. Errors explain what happened and what to do, in one line.

## Do's and Don'ts

### Do
- Keep the canvas pure black with the white starfield on every screen and overlay.
- Use the surface ladder (base → surface → raised) and 1px hairline/strong borders for all depth.
- Render all numbers, addresses, versions, and HWIDs in Geist Mono 11px.
- Keep one action per area; primary buttons are neutral glass, not colored.
- Respect `prefers-reduced-motion` (static stars).

### Don't
- Don't add nebulae, colored glows, or any hue to the background.
- Don't add color pickers, "warmth" options, memes, VPN, or plugins to the look.
- Don't put IP, window counter, avatar, or launcher name into the header.
- Don't add headings, slogans, stats, or hints to the Home screen.
- Don't use display type (84px) on Home.
- Don't use drop shadows, gradients, or colored accents outside the three status colors.

## Known Gaps

- **Accent tokens reconciled (02.11):** rules screen says `Accent / Neutral #F2F2F2`, styles panel has `Accent / Ice #E8EEF9` — resolved here: Neutral = primary accent, Ice = subtle highlight only. (Framer storyboard itself left untouched; read-only.)
- **Header vs storyboard:** the storyboard frames show IP + «4 окна» in the nav; the final UI drops them (see tab-strip above).
- **Breakpoints/responsive:** the design is a desktop launcher; tablet/mobile behavior is not specified.
- **Home GIF logo:** the small animated logo asset is referenced but not documented as a token.
