# Design tokens

The token spec for this solution's presentation projects (`Ui`, `Ui.Shell`, `Workflow.Ui`, `Workflow.Ui.Approvals`; see
`docs/dev/architecture.md#blazor-ui-layering`). One hand-authored source of truth, implemented with
[Lumeo](https://github.com/Brain2k-0005/Lumeo) variables and a few `--ui-*` custom properties, and kept in step with the
code by tests rather than codegen, a deliberate choice.

It has two sides, kept apart:

- **[The contract](#6-theming-contract-of-the-component-kit)** (§6): what the component kit and the module screens may
  take their look from. They carry no theme: they follow whichever shell or host styles them.
- **[The default theme](#7-default-theme-of-the-shell)** (§7): the colour scheme `goldbull` of the shared shell,
  `Ui.Shell`. A user can choose another scheme, and another shell brings its own.

Sections 1 to 4 are the validated reference values that §7 takes its status colours, chart lane colours, type scale and
shape from; the surfaces and action colours of §1.1 and §1.2 are the reference's own, which the shell replaces with
slate and indigo. Using, changing or replacing the theme, and where the fonts come from, is in
[theming in the UI shell](shell-sign-in-modules-and-theming.md#9-theming).

This repo has no pre-existing brand palette, so the values of sections 1 to 4 are a validated, brand-neutral default,
adopted as-is rather than re-derived. If a brand palette replaces them, swap the values in this file and check the new
set the same way: WCAG contrast ratios, and neighbouring chart colours that stay apart for colour-vision deficiency and
normal vision alike. The method, not just the numbers, is what has to keep passing.

---

## 1. Color

### 1.1 Chart / chrome surface & ink (WCAG-checked, light + dark)

Reference palette values, not the shell theme. The reference surfaces and ink that the figures of §1.3 and §1.4 were measured on. The shell's own are in §7.1.

| Role | Light | Dark | Light contrast vs surface | Dark contrast vs surface |
|---|---|---|---|---|
| Surface (cards, chart background) | `#fcfcfb` | `#1a1a19` | n/a | n/a |
| Page background | `#f9f9f7` | `#0d0d0d` | n/a | n/a |
| Text primary | `#0b0b0b` | `#ffffff` | 19.6:1 | 18.1:1 |
| Text secondary | `#52514e` | `#c3c2b7` | 7.3:1 | 10.2:1 |
| Text muted (axis/labels/placeholders) | `#898781` | `#898781` | 3.9:1 | 2.3:1 (large text / icons only) |
| Hairline border | `rgba(11,11,11,0.10)` | `rgba(255,255,255,0.10)` | decorative only | decorative only |
| Gridline | `#e1e0d9` | `#2c2c2a` | decorative only | decorative only |
| Baseline / axis line | `#c3c2b7` | `#383835` | 1.9:1 (structural, not text) | 1.6:1 (structural, not text) |

Contrast figures are WCAG relative-luminance ratios against the matching-mode surface. Text primary/secondary
clear 4.5:1 in both modes; text muted clears 3:1 in light mode only and does not carry body copy.

### 1.2 Brand / action colors

Reference palette values. The action colours of the default shell theme are in §7.1.


Light-mode Primary and Info are `#1a63bd`, a darker blue than slot 1 of the categorical palette (`#2a78d6`), for
contrast: `#2a78d6` is below 4.5:1 as link text on the page background (about 4.2:1) and on a surface (about 4.3:1), and
under white text on a filled button (about 4.4:1). Slot 1 keeps it, because chart lanes are shapes, not text.

| Role | Light | Dark | Usage |
|---|---|---|---|
| Primary | `#1a63bd` | `#3987e5` | Primary buttons, links, focus ring, active nav |
| Secondary | `#4a3aa7` | `#9085e9` | Secondary actions, sparingly, never for identity/data |
| Info | `#1a63bd` | `#3987e5` | Same as Primary; no separate info hue needed at this scale |

### 1.3 Status (fixed — never themed, never reused for anything else)

The reference palette's fixed status scale. Distinct from every categorical slot below, deliberately, so
a status color never impersonates a data series. Always paired with an icon + label; `warning` and `serious`
sit below 3:1 on the light surface by design: the icon+label pairing is the mitigation, not an oversight.

| Role | Light | Dark | Light contrast | Dark contrast | In the component kit |
|---|---|---|---|---|---|
| Good | `#0ca30c` | `#0ca30c` | 3.27:1 | 5.19:1 | `UiTone.Success`, `--color-success` |
| Warning | `#fab219` | `#fab219` | 1.79:1 (icon+label required) | 9.49:1 | `UiTone.Warning`, `--color-warning` |
| Serious | `#ec835a` | `#ec835a` | 2.57:1 (icon+label required) | 6.60:1 | `StatusChip.Serious`, `--ui-color-serious` |
| Critical | `#d03b3b` | `#d03b3b` | 4.68:1 | 3.62:1 | `UiTone.Error`, `--color-destructive` |

**Every row here is below 4.5:1 in at least one mode, so none of these colours is body text.** They are fills, borders
and marks. Text and icons of a status take the darker or lighter `-text` shade of the scheme (§7.1), and the text on a
status fill takes the matching `-foreground` colour: dark on Good and Warning, white on Critical (`on-good`,
`on-warning`, `on-critical` of §7.1). A status chip keeps its label in the normal text colour and colours only the icon,
and a chip without an icon of its own gets one from its tone, so a status never rests on colour alone.

### 1.4 Categorical palette — reserved for chart series

**Never reused for UI chrome, brand, or status.** Eight hues, fixed order. The Blazor run graph gives each node kind
one slot as an accent. Validated for colour-vision deficiency (CVD): worst adjacent CVD
ΔE 9.1 light / 8.4 dark (target ≥ 8), worst adjacent normal-vision ΔE 19.6 light / 19.3 dark (floor ≥ 15); all
hard gates pass in both modes on the *adjacent*-pairs check, which is the right check here because **colour is only a
secondary, redundant channel**: identity is carried by an icon and words in the run graph. These figures are measured,
not eyeballed.

| Slot | Hue | Light | Dark |
|---|---|---|---|
| 1 | blue | `#2a78d6` | `#3987e5` |
| 2 | orange | `#eb6834` | `#d95926` |
| 3 | aqua | `#1baf7a` | `#199e70` |
| 4 | yellow | `#eda100` | `#c98500` |
| 5 | magenta | `#e87ba4` | `#d55181` |
| 6 | green | `#008300` | `#008300` |
| 7 | violet | `#4a3aa7` | `#9085e9` |
| 8 | red | `#e34948` | `#e66767` |

**If a view ever needs to compare lanes side-by-side without x-position as the primary channel** (e.g. a
legend swatch grid, a bubble/scatter view of workflow instances), that is an *all-pairs* context, and this palette
only clears the all-pairs floor for its **first three slots** (worst pair CVD ΔE 9.2 light / 9.4 dark). Cap such a
view at 3 concurrent series, fold the rest into "Other," or facet. Do not extend past 3 in an all-pairs form.

Three light-mode slots (magenta, yellow, aqua) sit below 3:1 contrast on the light surface, so a lane using one
carries a direct label (the step/lane name) or a table view.

---

## 2. Typography

Sans throughout, with no display or serif face. The reference stack is `system-ui, -apple-system, "Segoe UI",
sans-serif`, the same stack for charts and for the page, so a chart's labels and the surrounding page never look
like they came from different type systems. The default theme puts its own families first (§7.3).

The reference scale. No style sheet declares these names; they say which sizes and weights to pick from.

| Token | Size / line-height | Weight | Usage |
|---|---|---|---|
| `display` | 40px / 48px | 600 | Page hero (rare; this is an operational UI, not marketing) |
| `heading-1` | 28px / 36px | 600 | Page title (e.g. "Workflows") |
| `heading-2` | 22px / 28px | 600 | Section heading (e.g. a detail-view card title) |
| `heading-3` | 17px / 24px | 600 | Subsection heading, table group header |
| `body` | 14px / 20px | 400 | Default body text |
| `body-dense` | 13px / 18px | 400 | Table cells, list rows, dense layouts |
| `caption` | 12px / 16px | 400 | Timestamps, helper text, muted metadata |
| `label` | 12px / 16px | 600, uppercase, 0.04em tracking | Navigation headings, column headers |
| `mono` | 13px / 20px | 400, `ui-monospace, "Cascadia Code", "SF Mono", monospace` | Instance/execution IDs, raw JSON viewer |

What the code sets: the shell gives the page 14px on a 20px line (`shell.css`); the page title is Lumeo's `Heading` at
level 1 and size `2xl`, which `PageHeader` renders; the style sheets of the kit and the screens use 12px, 13px, 14px,
16px and 20px (`0.75rem` to `1.25rem`) for everything else; machine text takes `--ui-font-mono` through the `ui-mono`
class (`MonoText`).

Tabular figures (`font-variant-numeric: tabular-nums`): the table under each trend chart of the dashboard.

---

## 3. Spacing

4px base unit, so every style sheet's values land on the same pixel grid.

| Token | Value | Typical use |
|---|---|---|
| `space-1` | 4px | Icon-to-label gap, tight inline spacing |
| `space-2` | 8px | Default gap between related controls |
| `space-3` | 12px | Form field vertical rhythm |
| `space-4` | 16px | Card padding, default section gap |
| `space-6` | 24px | Section-to-section spacing |
| `space-8` | 32px | Page-level top/bottom padding |
| `space-12` | 48px | Major layout separation (e.g. nav rail width unit) |
| `space-16` | 64px | Empty-state / hero vertical spacing |

The style sheets write these values in `rem` (`0.25rem` = 4px). Our markup uses no utility classes of Lumeo or
Tailwind; spacing is set in our own style sheets or by the parameters of a Lumeo layout component.

---

## 4. Borders over shadows

Every surface boundary that the kit and the screens draw is a 1px border of `--color-border` instead of a box-shadow.
Flatter, reads better in dense operational tables, and avoids the "floating card" look that fights with a data-dense
workflow list/detail UI.

- Our style sheets add one shadow, `--shadow-md` on the preview that floats over the run graph. Dialogs, menus, toasts
  and the other components of Lumeo keep Lumeo's own look.
- Corners follow the radius of the scheme, which the user can choose: surfaces take `--ui-radius-surface` (§6) and
  Lumeo's components take Lumeo's `--radius-*` variables, which it derives from `--radius`.

---

## 5. Where this is implemented

- **Components** (`Ui`, `Workflow.Ui`, `Workflow.Ui.Approvals`) hold no theme and follow the contract of §6. Their
  style sheets are `ui.css` and `workflow-ui.css`.
- **The default theme** is `Ui.Shell`'s: the colour scheme `goldbull-scheme.css`, which sets Lumeo's variables and the
  `--ui-*` properties of §6; `shell.css` for the layout; `fonts.css` and `ShellFonts` for the fonts. `ShellDocument`
  links the style sheets and writes the user's appearance into the page. The workflow app uses it.
- **The categorical palette (§1.4)** reaches the Blazor run graph and timeline as the contract's `--ui-chart-lane-*`
  properties ([theming the workflow screens](workflow-screens-detail-page-and-run-graph.md#7-theming)).

---

## 6. Theming contract of the component kit

The components of `Ui` and the screens of `Workflow.Ui` and `Workflow.Ui.Approvals` carry no theme: any shell styles
them, and `UiThemingRuleTests` (`test/architecture`) holds them to it. A host supplies Lumeo's style sheets and, if it
wants them, a colour scheme and the properties below. A component takes its look only from:

- the variables of Lumeo: `--color-*` (such as `--color-primary`, `--color-card`, `--color-border` and the `-text`,
  `-light` and `-foreground` shades of the statuses), `--radius-*` and `--shadow-*`;
- the custom properties below, each with a fallback made of Lumeo's variables, so a scheme that sets none of them still
  works.

| Custom property | Used for | Fallback |
|---|---|---|
| `--ui-font-mono` | identifiers, JSON and other machine text | `ui-monospace, monospace` |
| `--ui-radius-surface` | corners of surfaces and chips | `--radius-md`, `--radius-lg` or `--radius-xl`, by the size of the surface |
| `--ui-color-serious` | the icon of the status between warning and error | `--color-warning-text` |
| `--ui-chart-axis` | chart axes and the lines of the run graph | `--color-input` (timeline), `--color-border` (trend), `--color-muted-foreground` (graph lines) |
| `--ui-chart-gridline` | chart gridlines and the dots of the run graph | `--color-border` |
| `--ui-chart-lane-0` .. `--ui-chart-lane-7` | categorical chart colours (`UiChartLanes.Count` lanes) | `--color-chart-1` .. `--color-chart-5` for lanes 0 to 4; lanes 5, 6 and 7 mix two of those in `oklch` (3 with 4, 1 with 5, 4 with 5) |

Lumeo has five chart colours and the contract eight lanes, which is why the last three fallbacks are mixes.

A component never writes a colour or a font of its own. The rule rejects, in the compile items and static files of the
judged project (the third-party scripts that the kit serves are not read): hexadecimal colours, colour functions (`rgb()`,
`hsl()` and the like, except a relative colour made from a `--color-*` variable), named colours, colour tables and colours
built in code, the theme API of Lumeo (its theme service, theme builder and `themeManager` script, which only a shell
uses), font families other than the generic ones, `@font-face`, font files and any other `--ui-*` property. `inherit`,
`currentColor` and `transparent` are fine.

A host links Lumeo's `lumeo.css` and `lumeo-utilities.css`, the kit's `_content/GoldBull.Ui/ui.css`, and the style
sheets of its modules (`UiModule.StyleSheets`); [A custom host](shell-sign-in-modules-and-theming.md#8-a-custom-host) shows the whole document.

---

## 7. Default theme of the shell

The colour scheme `goldbull` of `Ui.Shell` (`goldbull-scheme.css`) is the default look of an application that uses the
shell: slate neutrals with an indigo primary. It applies to `[data-theme="goldbull"]`, in dark mode together with the
`dark` class. `ShellThemeTests` compares the style sheet with the table below, which is why every row has a name, and
computes the contrast of the pairs in §7.2.

### 7.1 Color tokens

| Token | Light | Dark | Lumeo variable or custom property |
|---|---|---|---|
| `primary` | `#4338ca` | `#a5b4fc` | `--color-primary`, `--color-info`, `--color-ring`, `--color-sidebar-primary` |
| `on-primary` | `#ffffff` | `#0b1120` | `--color-primary-foreground`, `--color-info-foreground` |
| `secondary` | `#475569` | `#94a3b8` | `--color-secondary-foreground` |
| `on-secondary` | `#ffffff` | `#0b1120` | no variable: Lumeo's secondary fill is a quiet one under `secondary` |
| `page` | `#f8fafc` | `#0b1120` | `--color-background` (slate) |
| `surface` | `#ffffff` | `#111827` | `--color-card`, `--color-popover`, `--color-sidebar` (slate) |
| `text` | `#0f172a` | `#f1f5f9` | `--color-foreground`, `--color-card-foreground`, `--color-popover-foreground` (slate) |
| `muted` | `#475569` | `#94a3b8` | `--color-muted-foreground` (slate) |
| `hairline` | `#e2e8f0` | `#1f2937` | `--color-border`, `--color-sidebar-border` (slate) |
| `input-border` | `#64748b` | `#64748b` | `--color-input` |
| `good` | `#0ca30c` | `#0ca30c` | `--color-success` |
| `on-good` | `#0b1120` | `#0b1120` | `--color-success-foreground` |
| `warning` | `#fab219` | `#fab219` | `--color-warning` |
| `on-warning` | `#0b1120` | `#0b1120` | `--color-warning-foreground` |
| `serious` | `#ec835a` | `#ec835a` | `--ui-color-serious` |
| `critical` | `#d03b3b` | `#d03b3b` | `--color-destructive` |
| `on-critical` | `#ffffff` | `#ffffff` | `--color-destructive-foreground` |
| `info-text` | `#3a2fb1` | `#7e93fb` | `--color-info-text` |
| `good-text` | `#097b09` | `#2fc02f` | `--color-success-text` |
| `warning-text` | `#8a5100` | `#e69f05` | `--color-warning-text` |
| `critical-text` | `#b52c2c` | `#f47c7c` | `--color-destructive-text` |
| `info-icon` | `#4338ca` | `#a5b4fc` | no variable: a kit icon of this tone takes `--color-info-text` |
| `good-icon` | `#0a8e0a` | `#0ca30c` | no variable: a kit icon of this tone takes `--color-success-text` |
| `warning-icon` | `#a47104` | `#fab219` | no variable: a kit icon of this tone takes `--color-warning-text` |
| `critical-icon` | `#d03b3b` | `#d24545` | no variable: a kit icon of this tone takes `--color-destructive-text` |
| `good-hover` | `#0a9a0a` | `#0a9a0a` | no variable: the hovered fill is derived from `good` |
| `chart-axis` | `#64748b` | `#64748b` | `--ui-chart-axis` |
| `chart-gridline` | `#e2e8f0` | `#1f2937` | `--ui-chart-gridline` |
| `chart-lane-0` | `#2a78d6` | `#3987e5` | `--ui-chart-lane-0` |
| `chart-lane-1` | `#eb6834` | `#d95926` | `--ui-chart-lane-1` |
| `chart-lane-2` | `#1baf7a` | `#199e70` | `--ui-chart-lane-2` |
| `chart-lane-3` | `#eda100` | `#c98500` | `--ui-chart-lane-3` |
| `chart-lane-4` | `#e87ba4` | `#d55181` | `--ui-chart-lane-4` |
| `chart-lane-5` | `#008300` | `#008300` | `--ui-chart-lane-5` |
| `chart-lane-6` | `#4a3aa7` | `#9085e9` | `--ui-chart-lane-6` |
| `chart-lane-7` | `#e34948` | `#e66767` | `--ui-chart-lane-7` |

The rows marked "slate" are the neutrals of the default base colour. A user who chooses another base colour gets Lumeo's
neutrals in their place; the brand, status and chart colours stay.

The scheme also sets these, which no row above names:

| Use | Variable | Light | Dark |
|---|---|---|---|
| Tinted info fill | `--color-info-light` | `#f4f3fc` | `#1a2134` |
| Tinted success fill | `--color-success-light` | `#f0f9f0` | `#112025` |
| Tinted warning fill | `--color-warning-light` | `#fffaf1` | `#1f2126` |
| Tinted destructive fill | `--color-destructive-light` | `#fcf3f3` | `#1c1a28` |
| Quiet fills (slate) | `--color-secondary`, `--color-muted`, `--color-accent` | `#f1f5f9` | `#1f2937` |
| Hovered navigation entry | `--color-sidebar-accent` | `#f1f5f9` | `#1f2937` |

The `--color-positive*` variables repeat the success ones, the text on the quiet fills is `muted` (secondary and muted)
or `text` (accent and sidebar accent), and Lumeo's five chart colours `--color-chart-1` to `--color-chart-5` are lanes 0
to 4. `--radius` is `0.5rem` until the user chooses another.

The status colors are the same in both modes and always come with an icon and a label. As text on the surface they
are below 4.5:1 in at least one mode (§1.3), so they color borders, marks and filled controls, not body copy.

The workflow dashboard draws its trend charts in status colours rather than lane colours: created in `--color-primary`,
completed in `--color-success`, failed in `--color-destructive` and any other end in `--color-warning`.

The eight lane colors are those of §1.4. They were validated again with the same script on the surfaces above (light
`#ffffff` and `#f8fafc`, dark `#111827` and `#0b1120`): every hard gate passes, with a worst adjacent CVD ΔE of 9.1
light and 8.4 dark. The light aqua, yellow and magenta lanes stay below 3:1 on the light surface, so a lane is never
the only thing that names a series.

### 7.2 Contrast

Both modes of the scheme, with the slate neutrals, meet WCAG 2.2 AA. `ShellThemeTests` computes the ratio of each pair
from the style sheet and fails below the threshold:

| Pairs | At least |
|---|---|
| `foreground` on `background` and `muted`; the `card`, `popover`, `accent`, `sidebar`, `sidebar-accent` and `sidebar-primary` foregrounds on their fills | 4.5:1 |
| `muted-foreground` on `background`, `card` and `muted`; `secondary-foreground` on `secondary`, `background` and `card` | 4.5:1 |
| `primary` as link text on `background` and `card` | 4.5:1 |
| the `-foreground` of `primary`, `info`, `success`, `positive`, `warning` and `destructive` on its fill | 4.5:1 |
| `info-text`, `success-text`, `warning-text` and `destructive-text` on `background`, `card` and their `-light` fill; `positive-text` on `positive-light` | 4.5:1 |
| `input` and `ring` on `background` and `card` | 3:1 |

(The names in this table are those of the Lumeo variables, without `--color-`.) Another base colour or another scheme
brings colours that this test does not check.

Two places need a rule of their own, because Lumeo's choice falls short:

- Lumeo thins the fill of a destructive button to 90% while it is hovered, which leaves its white text below 4.5:1 on a
  light page. The scheme keeps the fill instead.
- Lumeo writes a destructive alert in the fill colour of destructive buttons, which is below 4.5:1 on a dark page.
  `ui.css` gives it `--color-destructive-text`.

### 7.3 Type and shape

- Text: `Inter, system-ui, -apple-system, "Segoe UI", sans-serif`, with the scale of §2.
- Machine text (`--ui-font-mono`): `"JetBrains Mono", ui-monospace, "Cascadia Code", "SF Mono", monospace`.
- `Ui.Shell` ships both families as static web assets, unmodified, below `_content/GoldBull.Ui.Shell/fonts/`: Inter
  4.1 as the variable font (weights 100 to 900) and JetBrains Mono 2.304 in regular, medium and bold. `fonts.css`
  declares them with `font-display: swap`, so text shows in the next family of the list until a font has loaded. No
  italic font is shipped. §7.4 says when these copies apply.
- Both are licensed under the SIL Open Font License 1.1: the folder of each family holds its `OFL.txt`, and the package
  carries the notice (section "Fonts" of `THIRD-PARTY-NOTICES.md`).
- Corners: `--ui-radius-surface` is Lumeo's `--radius-lg`, which equals `--radius`, 8px by default, and what the user
  chose otherwise (0, 0.3, 0.5, 0.75 or 1 rem, unless the host offers other values).
- Hairlines instead of shadows (§4).

### 7.4 Where the fonts come from

The default theme names Inter and JetBrains Mono ([§7.3](#73-type-and-shape)). By default a
browser loads them from the copies in the `Ui.Shell` package and contacts no font service. A host can switch Google
Fonts on, with those copies as the fallback. The `ShellFonts` component does both: `ShellDocument` has it, and a document
of your own puts `<ShellFonts />` at the start of `<body>`, outside everything interactive (`shell.css` declares no
font).

- **Switch.** Off by default: the document links `fonts.css` only and names no address of Google.
  `UiShellOptions.UseFontCdn = true`, or the configuration value `Ui:UseFontCdn` set to `true`, switches Google Fonts
  on. Set it on the server, which renders the document. The points below apply while it is on.
- **Order.** A script of the package, `fonts.js`, adds the Google style sheet, so the first paint does not wait for
  Google. It links the local `fonts.css` instead when the style sheet fails or does not arrive within 3 seconds, and
  when the font files fail or take 3 seconds more. While Google answers, no font of the package is requested. Without
  JavaScript `fonts.css` applies. Enhanced navigation keeps the style sheet in use.
- **Privacy.** While the switch is on, **every user's browser contacts Google**, which receives the user's IP address,
  the browser's identification and normally the origin of the application. Leave it off where that is not allowed, and
  in a closed network: where a firewall leaves the requests open, each page load waits before it falls back.
- **Content-Security-Policy.** Allow `https://fonts.googleapis.com` under `style-src` and `https://fonts.gstatic.com`
  under `font-src`. A policy without them gets the copies, and the browser reports the violation. `fonts.js` is a file of
  the application (`script-src 'self'`) and `ShellFonts` has nothing inline. With the default policy of the shell host
  list the two services in `Ui:SecurityHeaders:AdditionalStyleSources` and `Ui:SecurityHeaders:AdditionalFontSources`
  ([security headers](shell.md#uisecurityheadersoptions)). The document's own inline scripts and styles are handled by
  that policy ([Theming](shell-sign-in-modules-and-theming.md#9-theming)).
- **Other fonts.** The switch does not follow `UiShellOptions.Appearance`: a scheme with other fonts leaves it off.
