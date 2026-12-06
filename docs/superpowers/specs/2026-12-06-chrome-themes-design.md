# Atelier and Binder chrome themes — design

Date: 2026-12-06
Status: awaiting approval

Lines marked **(call)** were decided by the designer, not the owner.

## Intent

Atelier and Binder each have a look of their own, and the owner wants both in
Cogas as themes: not their colours on Cogas's layout, but their chrome,
reproduced one to one. Atelier is dark iridescent glass over the desktop.
Binder is the Finder look: a floating sidebar, pill toolbar, traffic lights.

Cogas themes today are colour only. Nine palettes share one fixed shell. This
work gives a theme a second dimension, its **chrome style**, and adds the two
new styles beside the existing one.

## Sources of truth

The two apps are the specification. Where this document gives a number, it was
read from them; where it does not, the builder reads it from them. Nothing is
to be approximated from memory or taste.

| | Path | Stack |
|---|---|---|
| Atelier | `D:\Workhammer\Atelier` — `Theme\GlassTheme.cs`, `App.axaml`, `Views\MainWindow.axaml`, `Views\MainWindow.Appearance.cs`, `Views\MainWindow.ImageActions.cs` (dialogs) | Avalonia, portable almost as is |
| Binder | `D:\Workhammer\Binder\src` — `Binder\Theme\BinderTheme.xaml`, `Binder.Core\Settings\ThemePalette.cs`, `Binder\MainWindow.xaml`, `MainWindow.Chrome.cs`, `MainWindow.Theme.cs`, `MainWindow.Sidebar.cs`, `MainWindow.Settings.cs`, `Controls\WindowButtons.xaml(.cs)`, `Controls\CaptionButtons.cs` | WinUI 3, rebuilt by hand in Avalonia |

## Goals

- Two new entries in Settings → Themes, **Atelier Glass** and **Binder**,
  switchable live like the existing palettes.
- Each reproduces its source's window, sidebar or panes, toolbar, window
  buttons, buttons, cards, menus, popups, dialogs, typography and metrics.
- Each brings its source's own appearance controls.
- The nine existing palettes look exactly as they do now.

## Non-goals

- Big Picture. It keeps its own console looks and stays opaque.
- Mixing: a Classic palette on Glass chrome, or the reverse. **(call)** Glass
  and Finder carry their own colour systems; the nine palettes stay Classic.
- Windows high-contrast support, which Binder has and Cogas does not.
- Changing Atelier or Binder.

## Anti-goals

- A "glass-ish" or "mac-ish" approximation. If a value exists in the source it
  is used.
- Three copies of the shell that drift apart.
- Any visible change to the existing nine themes.

## What "one to one" can and cannot mean

Atelier is an image viewer with no sidebar; Binder is a file manager. Cogas
has pages neither has: a cover grid, store pages, a storage chart. So:

- **Copied exactly:** the window and its backdrop, window buttons, the
  containers (sidebar panel, panes, bars, cards, pills), every control style,
  menus, popups, dialogs, fonts, radii, paddings, colours and the appearance
  controls.
- **Applied, not copied:** how Cogas's own content sits in those containers.
  A cover tile on Glass is a Cogas tile drawn with Atelier's card, stroke and
  accent rules.

## Approaches

1. *One shell, three chrome styles.* **Chosen by the owner.** The main window's
   structural parts become swappable; a theme names a style; pages are
   maintained once.
2. *Three separate shells.* The most literal, but every later change to the
   sidebar or top bar is made three times.
3. *Colours only.* Not a copy of the chrome; ruled out.

## Design

### A theme gains a chrome style

`ThemeDefinition` gets `Chrome` (`Classic`, `Glass`, `Finder`), default
`Classic`. `ThemeCatalog` gets two more entries. `ThemeManager.ApplyTheme`
sets a class on every open window (`chrome-classic`, `chrome-glass`,
`chrome-finder`) and swaps the shell parts.

### Step zero: make the shell themeable, changing nothing visible

Today the shell cannot be restyled by a class. Four things are fixed first,
with Classic as the only style and screenshots before and after to prove
nothing moved:

1. **Shape and elevation tokens.** Radii, paddings and shadows are literals in
   `App.axaml` and the views (radii 6, 8, 10, 12, 16 throughout). They become
   resources: `RadiusControl`, `RadiusRow`, `RadiusCard`, `RadiusFrame`,
   `RadiusPill`, `ShadowFrame`, `ShadowOverlay`, and the handful of paddings
   that differ between styles.
2. **Sidebar ink tokens.** About 25 literals (`#D0E3DA`, `#7F9489`, `#A8BBB1`,
   `#5F7268`, `#8FA89B`, white overlays) assume a dark sidebar. They become
   `SidebarText`, `SidebarMuted`, `SidebarDim` and the existing overlay
   tokens. Binder's light theme has a light sidebar and needs this.
3. **Inline layout moves into styles.** The content card's margin, radius and
   shadow, the 48-high top bar row and the sidebar paddings are local values
   that beat any style setter.
4. **Shell parts.** `MainWindow.axaml` is rebuilt around six parts, each a
   templated control whose template is chosen by chrome style:

| Part | Classic today | Glass | Finder |
|---|---|---|---|
| `WindowBackdrop` | opaque `BgSidebar` | OS backdrop, `GlassBackdrop`, `GlassSheen` | acrylic in the window colour |
| `SidebarFrame` | none; the backdrop shows through | a pane | a floating rounded panel |
| `ShellBar` | 48-high bar inside the card | 40-high title strip | 60-high toolbar of pills |
| `WindowButtons` | three custom buttons, right | system buttons | traffic lights, or Windows-style |
| `ContentFrame` | rounded card with shadow | none | none |
| `PageHeader` | each view's own `BgTopBar` border | chrome bar with divider | plain, no fill |

   `PageHeader` replaces the header border each of the seven views draws for
   itself, so there is one place to restyle it.

Remaining literal colours in the views (about 115, most of them Big Picture
previews and controller glyphs in Settings, which are intentionally fixed) are
left alone unless they sit on a surface that changes.

### Atelier Glass

`GlassTheme.cs` is ported, including its colour maths, into
`Services/GlassTheme.cs`. It keeps writing the `Atelier.*` brushes. Two things
differ from a straight copy:

- Atelier declares a dark Fluent palette with accent `#9A80F2`, and
  `GlassTheme` adjusts that palette's accent; Cogas declares none, so the
  adjustment would silently do nothing. Cogas declares the same dark palette.
- `GlassTheme` writes app-wide Fluent keys (`ButtonBackground`,
  `ToolTipBackground`, `MenuFlyoutPresenter*`, `ToggleButton*` and others)
  that `ThemeManager.ApplyTheme` never resets. Every key a chrome style
  writes is recorded and removed when the style changes, so nothing leaks
  into Classic after a live switch. Big Picture is checked for the same leak.

A mapping then points Cogas's tokens at the `Atelier.*` brushes, so every
existing view follows:

| Cogas token | Atelier brush |
|---|---|
| `Bg0`, `BgTopBar` | transparent over the glass / `ChromeBrush` |
| `BgSidebar` | `PaneBrush` |
| `BgElevated` | `PopupBrush` |
| `Surface`, `SurfaceHover`, `SurfaceActive` | `CardBrush`, `CardHoverBrush`, `CardPressedBrush` |
| `Line`, `LineBright`, `LineSubtle` | `StrokeBrush`, `StrokeStrongBrush`, `DividerBrush` |
| `Text`, `Muted`, `Dim` | `TextBrush`, `TextSecondaryBrush`/`TextMutedBrush`, `TextFaintBrush` |
| `Accent`, `AccentHover` | `AccentSolidBrush`, `AccentSolidHoverBrush` |
| `Cyan` | `AccentBrush` |
| `AccentMuted`, `CyanMuted` | `AccentSoftBrush` |
| `Red`, `Green`, `Gold` | `DangerBrush`, `SuccessBrush`, `WarmBrush` |

- **Window.** Transparent, `Mica, AcrylicBlur` by default, attached with
  `GlassTheme.Attach` so it falls back to an opaque base without composition.
  Text rendering stays greyscale antialias. **System caption buttons**, as in
  Atelier: under Glass the window drops `NoChrome` and uses
  `ExtendClientAreaTitleBarHeightHint="-1"`; the right 150 px of the title
  strip is kept clear for them.
- **Layers.** OS backdrop, `Border.GlassBackdrop` (`Atelier.BackdropBrush`),
  `Border.GlassSheen` (`Atelier.SheenBrush`), then content.
- **Title strip.** 40 high, drag region, 18 px icon, title "Cogas" at 12.5
  SemiBold with letter spacing 0.3, left margin 16. The breadcrumb follows the
  title in `TextMutedBrush`; the sync pill sits left of the 150 px clear zone.
  The sidebar's own "COGAS" lockup is not shown under Glass, since the title
  strip already names the app. The pane header's Eyebrow reads `NAVIGATE`.
  **(call)**
- **Sidebar as a pane.** Atelier has no sidebar; its side pane is the model:
  `PaneBrush`, no border, a 1 px `DividerBrush` splitter, header with the 3x14
  accent-gradient bar and an Eyebrow label. Navigation rows follow Atelier's
  menu items: radius 6, padding 12,7, 13 px, hover `CardHoverBrush`, selected
  `AccentSoftBrush` with `AccentStrokeBrush`. **(call)**
- **Content.** No card frame; pages sit directly on the glass. `PageHeader` is
  Atelier's chrome bar: `ChromeBrush` with a 1 px divider.
- **Controls.** `Border.Card` (rim-lit, radius 12), `Button.Modern`, `Accent`,
  `Danger`, `Icon`, `RadioButton.Segment`, `TextBlock.Eyebrow`, menus,
  flyouts (radius 10, padding 4), tooltips (radius 8, padding 10,6) and
  transitions (0.15 s brushes, 0.1 s press scale 0.96) are taken from
  Atelier's `App.axaml` and mapped onto Cogas's class names. No shadows
  anywhere: Atelier has none.
- **Font.** `Segoe UI Variable Text, Segoe UI, Arial, sans-serif`.
- **Appearance controls,** shown in Settings when this theme is selected, the
  same five as Atelier's dialog with the same defaults: material (Mica,
  Acrylic, Blur, Solid), tint (the seven presets plus a hue slider),
  glassiness 60 %, transparency 55 %, colour level 50 %. They apply as they
  move.
- **Dialogs.** `AddGameWindow`, `LaunchOptionsWindow` and the in-window
  overlays use `GlassTheme.Host` with the dialog backdrop brush, margins
  28,44,28,24, and Atelier's dialog buttons. The two windows stay separate OS
  windows with system caption buttons, exactly as Atelier's dialogs are.

### Binder

`ThemePalette`'s Dark and Light tables are ported value for value into
`Services/FinderTheme.cs`, with `TextOn`. Tokens map the same way as above
(`ContentBackground` to `Bg0`, `SidebarBackground` to `BgSidebar`,
`PillBackground` to `Surface`, `PrimaryText` to `Text`, and so on; the builder
completes the table from the two files).

- **Window.** Acrylic behind everything in the theme's window colour. Binder
  drives a `DesktopAcrylicController` (tint opacity `1 - transparency`,
  luminosity `max(0.1, 1 - 0.8 * transparency)`); Avalonia's equivalent is an
  acrylic material layer over an `AcrylicBlur` window, tuned by eye against
  Binder running beside it. The window itself takes the system's rounded
  corners, as Binder's does (`DWMWCP_ROUND`); radius 14 belongs to Binder's
  dialogs and preference cards, not its window.
- **Cogas's own shell items.** The "COGAS" lockup is not shown in the sidebar:
  Binder has no brand there, and the 44-high button slot is followed directly
  by the navigation. The breadcrumb follows the toolbar title in
  `SecondaryText` at 13 px with Binder's `›` separator. The sync status is a
  pill of its own, placed before the search pill, shown only while syncing.
  **(call)**
- **Sidebar.** A floating panel: margin 8,8,0,8, radius 12, 1 px
  `SidebarBorder`, `SidebarBackground` at the sidebar-transparency opacity.
  A 44-high slot at the top holds the window buttons. Section headers are 12 px
  SemiBold in `SecondaryText`, not uppercased. Rows are 32 high, radius 8,
  padding 10,0, icon 17, gap 12, label 14; selected is `SidebarSelected` with
  no text colour change. The splitter is 7 px wide and invisible.
- **Toolbar.** 60 high, padding 12,10, pills 40 high with radius 20,
  `PillBackground`, 1 px `PillBorder`, spaced 10 apart; ghost buttons inside
  with radius 18. In order:
  1. Back and forward pill (two 44-wide buttons, 1x20 divider). Cogas gains a
     small page history so these work: the pages visited, and inside Library
     the game detail that was open. **(call)**
  2. Title: the current page's icon at 20 px and name at 16 px Bold.
  3. The current page's own actions, as pills, where a page has them.
  4. Search pill, collapsed to a 40 px button until used, wired to the current
     page's search where it has one.
  5. The right-hand window-button slot.
- **Window buttons.** Three choices, as in Binder: traffic lights on the left
  (default), traffic lights on the right (mirrored), or Windows-style.
  - Traffic lights: 12 px circles, 8 apart; `#FF5F57`, `#FEBC2E`, `#28C840`;
    all `#4A4A4D` when the window is inactive; hovering the group restores the
    colours and shows the glyphs in `#5A1A12`. Resting 600 ms on green opens
    Windows snap layouts; Binder's `SnapLayouts` helper is ported.
  - Windows-style: 46x32, close hover `#C42B1C`, group at 0.55 opacity when
    inactive.
- **Content.** No card frame. Lists use Binder's row: 24 high where the
  content is a list, full-pill radius, banding, hover `RowHover`, selected
  `AccentBrush` with `SelectedText`. Cover tiles use Binder's icon-tile
  treatment: radius 12, accent when selected.
- **Popups.** Context menus radius 10, padding 4. Dialogs radius 14,
  `PopupBackground`, action buttons 32 high with radius 16, primary in the
  accent. Overlays use `PrefsScrim` and Binder's preferences card (radius 14,
  group cards radius 10).
- **The two dialog windows** (`AddGameWindow`, `LaunchOptionsWindow`) stay
  separate OS windows; turning them into in-window sheets is a rewrite this
  work does not need. Under Binder they extend into the title bar, take
  `PopupBackground`, the system's corner rounding, Binder's dialog buttons,
  and the header lights Binder's preferences sheet uses: a red close light
  and two grey ones, on the side the window-buttons setting says. **(call)**
- **Font.** Inter Medium by default, SemiBold and Bold where Binder uses them.
  Cogas already bundles Inter.
- **No animations,** as in Binder: hover and selection are instant.
- **Appearance controls,** shown in Settings when this theme is selected:
  Dark, Light or Auto; accent (Magenta `#B8327A` default, Blue `#0A84FF`,
  Purple `#BF5AF2`, Pink `#FF375F`, Orange `#FF9F0A`, Green `#30D158`,
  Graphite `#8E8E93`, or custom); window transparency (default 14 %); sidebar
  transparency (default 28 %); reduce transparency; window buttons position.

### Fonts

The font is remembered per chrome style. **(call)** The existing `font`
setting stays the Classic font and is never touched by the other two, so
trying Binder and coming back leaves Classic exactly as it was. Glass and
Finder each have their own setting (`font_glass`, `font_finder`), empty by
default, which means "that app's own font". The picker shows the font of the
style in use, with a first entry named for the app's own font. Binder's
Medium default weight applies only while Finder is on its own font; a font
the user picks is used at its normal weight.

The brand serif on the "COGAS" wordmark is Classic only.

### Settings and storage

- The theme list shows the two new themes first in a "Signature" group, each
  with a drawn preview like the Big Picture style picker already uses, then
  the nine palettes. **(call)**
- Appearance values are stored as settings keys (`glass_material`,
  `glass_tint`, `glass_glassiness`, `glass_transparency`, `glass_color_level`,
  `finder_theme`, `finder_accent`, `finder_window_transparency`,
  `finder_sidebar_transparency`, `finder_reduce_transparency`,
  `finder_window_buttons`). They follow the Settings page's existing rule:
  live preview while editing, written on Save, restored on Revert.
- **Startup.** Today the window is shown first and the theme applied after,
  because settings live in SQLite and the app deliberately does no database
  work before the window appears. A glass or acrylic window would flash
  opaque Classic first. So the chosen theme and its appearance values are
  also written, on Save, to a small `appearance.json` beside the database in
  `%APPDATA%\fezcode\cogas`, and that one file is read before the window is
  created. The database stays the truth; if the file is missing or
  unreadable the app starts Classic and corrects itself after boot, as now.
  **(call)** The cost is one small file read on the startup path, which is
  measured with the existing `StartupTrace`.

### Risks

- **Translucency cost.** Big Picture was made opaque because a see-through
  full-screen window stuttered. The main window is not full-screen, and both
  styles offer an opaque mode (Solid material; Reduce transparency). If the
  cover grid scrolls badly on glass, the grid area gets an opaque backing.
- **Acrylic is not identical across frameworks.** Binder's acrylic comes from
  WinUI's controller, Atelier's from Avalonia. Glass will match Atelier
  exactly; Finder's backdrop is matched by eye and may differ slightly in
  blur character. Everything drawn by Cogas itself matches exactly.
- **Step zero touches every view.** It is done and verified on its own before
  either new style is started.

### Build order

1. Step zero (tokens, sidebar ink, shell parts) with Classic unchanged.
2. Atelier Glass and its appearance controls.
3. Binder and its appearance controls, light and dark.
4. Settings picker, startup ordering, the two dialog windows.

### Testing

- Unit tests: the ported `GlassTheme` colour maths give, for the default
  appearance, the values Atelier's own maths give (backdrop `#96221B38`,
  accent `#AB95F4`, solid accent `#6F56BF`; the brushes in Atelier's
  `App.axaml` are placeholders that are overwritten at startup and are not
  the reference); switching from Glass or Finder back to Classic leaves no
  resource key behind; the Finder tables equal Binder's; `TextOn`; appearance values
  clamp and survive a save and reload; every `ThemeDefinition` maps every
  token.
- Visual: the app is run in each style and compared against Atelier and Binder
  running beside it, part by part, at 100 % and 150 % scaling, light and dark.
  The nine Classic palettes are compared against screenshots taken before
  step zero.

## Left to the builder

- Whether a shell part is a templated control, a `ContentControl` with data
  templates, or a control theme, as long as each exists once.
- The token names for shape and elevation.
- How each page's own actions and search are exposed to the Finder toolbar.
- The exact acrylic material values for Finder, matched by eye.
