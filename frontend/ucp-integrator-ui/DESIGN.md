---
name: UCP Integrator Console
description: Admin console for the UCP gateway, drawn as border-post paperwork with state carried by entry stamps.
colors:
  navy-950: "#141f3a"
  navy-900: "#1d2b4f"
  navy-800: "#283a66"
  navy-700: "#3a4c79"
  navy-300: "#aeb7cc"
  navy-200: "#cdd3e1"
  paper: "#f3f4f1"
  sheet: "#ffffff"
  rule: "#c9cdd6"
  rule-soft: "#e3e5e9"
  ink: "#1d2b4f"
  ink-muted: "#4f5a70"
  cleared: "#2e6b4f"
  cleared-wash: "#e5efe8"
  pending: "#5b3fa0"
  pending-wash: "#ece8f5"
  refused: "#b3261e"
  refused-wash: "#f8e6e4"
  void: "#4f5a70"
  void-wash: "#eceef1"
typography:
  headline:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "1.75rem"
    fontWeight: 800
    lineHeight: "2.125rem"
    fontVariation: "'wdth' 85"
  title:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 700
    lineHeight: "1.5rem"
  body:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: "1.25rem"
  lede:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: "1.5rem"
  label:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 600
    lineHeight: "1.25rem"
  caption:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "0.75rem"
    fontWeight: 400
    lineHeight: "1rem"
  stamp:
    fontFamily: "Noto Sans Variable, Noto Sans Georgian Variable, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 800
    lineHeight: 1
    letterSpacing: "0.08em"
    fontVariation: "'wdth' 75"
  code:
    fontFamily: "Noto Sans Mono Variable, ui-monospace, monospace"
    fontSize: "0.75rem"
    fontWeight: 400
    lineHeight: "1rem"
rounded:
  none: "0px"
spacing:
  field-gap: "6px"
  form-gap: "20px"
  sheet-x: "20px"
  sheet-x-wide: "24px"
  sheet-y: "20px"
  page-gap: "32px"
  page-x: "16px"
  page-x-wide: "32px"
components:
  button-primary:
    backgroundColor: "{colors.navy-900}"
    textColor: "{colors.sheet}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
    padding: "0 20px"
    height: "44px"
  button-primary-hover:
    backgroundColor: "{colors.navy-800}"
  button-primary-active:
    backgroundColor: "{colors.navy-950}"
  button-primary-disabled:
    backgroundColor: "{colors.navy-700}"
    textColor: "{colors.navy-200}"
  button-secondary:
    backgroundColor: "{colors.sheet}"
    textColor: "{colors.ink}"
    typography: "{typography.label}"
    rounded: "{rounded.none}"
    padding: "0 20px"
    height: "44px"
  button-secondary-hover:
    backgroundColor: "{colors.paper}"
  button-secondary-active:
    backgroundColor: "{colors.rule-soft}"
  button-quiet:
    textColor: "{colors.ink}"
    typography: "{typography.label}"
    height: "44px"
  text-field:
    backgroundColor: "{colors.sheet}"
    textColor: "{colors.ink}"
    rounded: "{rounded.none}"
    padding: "0 12px"
    height: "44px"
  stamp-cleared:
    backgroundColor: "{colors.cleared-wash}"
    textColor: "{colors.cleared}"
    typography: "{typography.stamp}"
    rounded: "{rounded.none}"
    padding: "4px 10px"
  stamp-pending:
    backgroundColor: "{colors.pending-wash}"
    textColor: "{colors.pending}"
    typography: "{typography.stamp}"
    padding: "4px 10px"
  stamp-refused:
    backgroundColor: "{colors.refused-wash}"
    textColor: "{colors.refused}"
    typography: "{typography.stamp}"
    padding: "4px 10px"
  stamp-void:
    backgroundColor: "{colors.void-wash}"
    textColor: "{colors.void}"
    typography: "{typography.stamp}"
    padding: "4px 10px"
  form-sheet:
    backgroundColor: "{colors.sheet}"
    rounded: "{rounded.none}"
    width: "448px"
  nav-item:
    textColor: "{colors.navy-200}"
    typography: "{typography.label}"
    padding: "0 20px"
    height: "44px"
  nav-item-active:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.navy-900}"
  nav-item-future:
    textColor: "{colors.navy-300}"
---

# Design System: UCP Integrator Console

## Overview

**Creative North Star: "The Checkpoint"**

The console is the border post between AI agents and the store. Every screen is official paperwork: a solid navy field holds the post (navigation rail, sign-in panel, mobile bars), and the work happens on white form sheets laid on pale cool paper, ruled in hairlines and divided by dashed perforations. State is never a colored pill; it is an inked rubber stamp, condensed caps in a bordered box, slightly rotated, in the ink of its verdict.

The world is flat and committed. Colour fields are solid, corners are square, there are no gradients and no resting shadows. Density is operational rather than sparse: 44px rows, labelled fields, ruled tables, and a navigation that shows the whole product with not-yet-built areas marked by the phase that delivers them. It reads the same in English and Georgian, and on a phone as on a desk.

The system rejects the category default of rounded cards floating on slate with a blue accent, and the dark-terminal costume.

**Key Characteristics:**
- Navy field for the post, white ruled sheets on paper for the work.
- State carried only by four stamp inks (cleared, pending, refused, void).
- Square corners everywhere; hairline rules and 2px dashed perforations as the only dividers.
- Noto Sans with condensed widths for headings, stamps and figures; mono only for codes and versions.
- Bilingual (en, ka) with Georgian-aware casing.

## Colors

A single navy carries identity; four state inks carry verdicts; everything else is paper, sheet and rule.

### Primary
- **Post Navy** (navy-900): the rail, the sign-in panel, the mobile top bar, primary buttons, the active language segment, the focus ring on light surfaces. Also the text ink (ink shares this value).
- **Navy steps** (navy-950 / 800 / 700): pressed, hover and disabled fills on navy controls; navy-700 is also the rail's internal divider and the account initial tile. navy-950 at 60% is the drawer backdrop.
- **Navy tints** (navy-300 / 200): text on the navy field. navy-200 for live nav items, navy-300 for phase-marked future areas, protocol line and secondary text; navy-200 is also the text selection fill.

### Neutral
- **Cool Paper** (paper): page ground, top bar on desktop, hover fill on light controls, the active nav item.
- **Sheet White** (sheet): form sheets, tables, inputs, menus.
- **Rule** (rule): sheet borders, input borders at rest, dashed perforations, scrollbar thumb.
- **Soft Rule** (rule-soft): row dividers inside tables and between status fields.
- **Muted Ink** (ink-muted): ledes, detail text, column headers, hints, placeholders.

### State inks
- **Cleared Green** (cleared / cleared-wash): a state that has passed (gateway online).
- **Pending Violet** (pending / pending-wash): a state in progress (checking). Also the text caret in inputs.
- **Refused Red** (refused / refused-wash): a failed or blocked state, form errors, the alert banner.
- **Void Slate** (void / void-wash): a state that does not exist yet (not connected, none, unreached stages).

### Named Rules
**The Ink Is Verdict Rule.** Cleared, pending, refused and void are spent only on state: stamps, errors, the stage strip. Violet never decorates; the caret is the one non-state use. In a chart, refused red marks only gateway failures, which are themselves a verdict; volume is navy, and agent rejections are navy with the `hatch` texture.

**The One Navy Rule.** Navy is the only identity colour. There is no secondary brand accent and no blue link colour; links are ink with a rule-coloured underline.

## Typography

**Body Font:** Noto Sans Variable with Noto Sans Georgian Variable (system-ui fallback)
**Label/Mono Font:** Noto Sans Mono Variable (ui-monospace fallback)

**Character:** One humanist sans family across Latin and Mkhedruli, with the width axis doing the work a display face would: headings set at 85% width, stamps and step numerals at 75%. Mono appears only where the content is a code.

### Hierarchy
- **Headline** (800, 1.75rem / 2.125rem, width 85%): page titles and form sheet titles, balanced wrapping.
- **Title** (700, 1rem / 1.5rem): sheet section headings above a perforation; status field labels at 0.875rem bold.
- **Lede** (400, 1rem / 1.5rem, ink-muted): one line of context under the page title, capped at 70ch.
- **Body** (400, 0.875rem / 1.25rem): table cells, detail text, menu items.
- **Label** (600, 0.875rem): field labels, buttons, nav items, the desktop top-bar area name.
- **Caption** (400, 0.75rem): hints, column headers, phase markers, stage names.
- **Stamp** (800, 0.875rem, line-height 1, tracking 0.08em, uppercase, width 75%): state stamps only.
- **Code** (mono, 0.75rem to 0.875rem): protocol version and identifiers.

### Named Rules
**The Mkhedruli Has No Case Rule.** Anything uppercased carries the `caps` hook, which removes uppercase and tracking under `:lang(ka)`. Uppercasing Georgian switches it to Mtavruli, which is reserved for titles.

**The Tabular Figures Rule.** Phase numbers, step numerals and anything counted are set in tabular numerals; column figures align right.

The condensed width applies to Latin only: the Georgian face is loaded without a width axis, so Georgian headings and stamps render at normal width. Brand name stays untranslated in both languages.

## Layout

- **Desktop (lg, 1024px+):** a two-column grid, 15.5rem (248px) sticky navy rail and a fluid work column. The work column opens with a 64px top bar on paper (area name left, language switch and account right, rule hairline below), then the page at 32px side padding and 32px top.
- **Below lg:** the rail becomes a modal drawer (min(20rem, 86vw)) opened from a 56px navy top bar holding the menu button and wordmark. Page padding is 16px, 24px from sm.
- **Page body:** max 72rem (6xl), centred, sections stacked 32px apart.
- **Sheets:** content inset 20px, 24px from sm; status fields 20px vertical.
- **Status sheet:** three fields in a row from md, separated by soft-rule verticals; stacked with soft-rule horizontals below md.
- **Ruled table:** stacks below sm; each row becomes a 3rem numeral column beside stacked what / where / when lines, with the header kept for screen readers only.
- **Sign-in:** two columns on lg (navy panel minmax(22rem, 5fr), entry 7fr); below lg the panel collapses to a band above the form.
- **Touch:** every interactive element is at least 44px in its smallest dimension. No horizontal page scroll at any width.

## Elevation & Depth

Flat by construction. Depth comes from the field/paper/sheet layering and from hairline rules, never from shadow at rest.

### Shadow Vocabulary
- **Overlay** (`box-shadow: 0 12px 32px -8px rgb(20 31 58 / 0.28)`): popover menus only (the account menu).
- **Drawer scrim** (navy-950 at 60%): behind the mobile navigation dialog.

### Named Rules
**The Overlays Only Rule.** A shadow means "this floats above the page and will go away". Sheets, tables, buttons and stamps never carry one.

## Shapes

Square corners throughout (0px). Borders are 1px hairlines in rule; a 2px border in current ink frames a stamp; perforations are 2px dashed rule lines between a sheet's heading block and its body. The only rotation in the system is the stamp's -4deg. The wordmark is a stroked line mark (two posts and a raised barrier) with square caps.

## Components

### Buttons
Committed, rectangular, no ornament.
- **Shape:** square (0px), minimum height 44px, 20px horizontal padding, 600 weight at 0.875rem.
- **Primary:** navy-900 fill, white text; hover navy-800, active navy-950; disabled navy-700 fill with navy-200 text.
- **Secondary:** 1px navy-900 border on sheet white, ink text; hover paper, active rule-soft.
- **Quiet:** ink text with a rule-coloured underline that darkens to ink on hover; used for secondary actions such as sign out on the change-password sheet.
- **Transition:** colour only, 150ms.

### Inputs / Fields
- **Style:** label above (0.875rem, 600), 44px box with 1px rule border on sheet white, 12px text inset, body text at 1rem.
- **Hover / Focus:** border moves to navy-700 on hover, navy-900 when focused; the global focus ring sits outside.
- **Error:** border and message in refused red with a leading alert icon; the field is marked invalid and the message is linked.
- **Hint:** caption in ink-muted below the box.
- **Password:** a 44px trailing toggle (eye / eye-off line icon) inside the box.

### Stamp (signature)
The console's state mark. Uppercase condensed caps (see Stamp type), a 2px border in the current ink over the matching wash, 4px by 10px padding, rotated -4deg. Four tones: cleared, pending, refused, void. It sits still on first render and presses in (scale 1.18 to 1, 220ms, expo-out) only when its tone or wording changes. Georgian stamps are not uppercased.

### Form Sheet
A white sheet, 1px rule border, max 28rem: heading block (optional badge, headline, muted intro), a 2px dashed perforation, then the fields stacked 20px apart. The same heading-perforation-body anatomy is used by the overview's status sheet and setup table.

### Status Field
A label and its stamp on one line, the stamp right-aligned; muted detail below; optional attached content (the stage strip). The gateway field is a polite live region.

### Stage Strip
The connector lifecycle as a fixed three-step scale: draft, tested, published. Each step is a 6px bar with a caption below; an unreached step is a dashed void outline.

### Ruled Table
A sheet with a perforated heading, caption-size muted column headers, soft-rule row dividers, a condensed 800-weight step numeral, and the last column right-aligned in tabular figures.

### Ledger Chart
Monitoring's traffic, drawn by hand (no chart library). Stacked columns in a ledger: answered navy-800, rejected the `hatch` utility (a 45° navy-700 hairline on navy-200, so the series is told apart by pattern as well as tone), failed refused red, a 1px sheet gap between stacked fills. Latency is its own small plot below, never a second axis on the same chart. One crosshair spans both; the plot is a keyboard slider whose readout line above names the interval in bold tabular figures. A legend always sits below, and a "Show the figures as a table" disclosure carries every value. Funnels are ruled 12px navy bars on paper, each with its count and share.

### Totals Line
A window's tally as one ruled ledger line, not a row of tiles: on phones label left and figure right, one row each; wider up, six right-aligned columns divided by soft rules. Figures are condensed 800-weight tabular numerals; shares follow in muted text at one decimal.

### Alert
A refused-red 1px box on refused-wash with a leading alert icon and the message in refused red; announced as an alert. Used for form-level errors and session notices.

### Navigation
- **Rail:** wordmark at top, the full list of areas, protocol version in mono at the foot above a navy-700 rule.
- **Item:** 44px row, 18px line icon, 0.875rem 600 in navy-200; hover navy-800 fill and white text.
- **Active:** paper fill with navy-900 text, so the current page reads as a sheet tab cut into the rail.
- **Future area:** navy-300 text at normal weight with its phase marker right-aligned in caption tabular figures; not a link.
- **Mobile:** the same list in a left drawer dialog that slides in (translate from -100%, 200ms, expo-out), language switch at its foot; closes on route change, Esc, button or backdrop.

### Language Switch
A bordered two-segment toggle (EN / ქა), each segment 44px square; the active segment is filled (navy on light, white on navy), the other is plain. An inverse variant serves the navy surfaces.

### Account Menu
A trigger with a square navy-700 initial tile, email and role; opens a 288px sheet popover with the overlay shadow, an identity block above a rule, and 44px menu rows with line icons and paper hover.

## Do's and Don'ts

### Do:
- **Do** keep corners square (0px) on every surface, control and overlay.
- **Do** carry state with a Stamp in one of the four inks, and press it only when the state changes from a visible prior state.
- **Do** separate a sheet's heading from its body with the 2px dashed rule perforation.
- **Do** use a 2px navy-900 focus ring at 2px offset on light surfaces and a white ring inside any `on-navy` surface.
- **Do** add the `caps` hook to every uppercased string so Georgian renders without case.
- **Do** set counted figures in tabular numerals and right-align numeric columns.
- **Do** keep every interactive target at least 44px.
- **Do** show not-yet-built areas in place, muted and marked with their phase, rather than hiding them.

### Don't:
- **Don't** use rounded cards, gradients, or shadows on anything that is not an overlay.
- **Don't** use the pending violet or any state ink for decoration, links or emphasis.
- **Don't** introduce a second brand accent or a blue link colour.
- **Don't** uppercase Georgian text or translate the brand name.
- **Don't** use Noto Sans Mono for prose; it is for codes, versions and identifiers.
- **Don't** animate a stamp on first render or on every re-render.
