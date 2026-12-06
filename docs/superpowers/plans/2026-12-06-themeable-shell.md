# Themeable Shell Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make Cogas's shell restylable by a chrome style, with Classic as the only style and no visible change to any of the nine existing themes.

**Architecture:** Three kinds of literal become tokens (sidebar ink, shape, elevation), written by `ThemeManager` from pure, testable tables. The structural pieces of `MainWindow.axaml` become six small controls whose templates are selected by a `chrome-*` class on the window. Every page header and footer goes through one shared control.

**Tech Stack:** C# 12, .NET 8, Avalonia 11.1.0, ReactiveUI, xUnit 2.8.

**Spec:** `docs/superpowers/specs/2026-12-06-chrome-themes-design.md` (this plan is its "Step zero"; Glass and Binder get their own plans once this lands).

## Global Constraints

- No visible change to the nine existing themes. Every task that touches XAML ends with the screenshot comparison from Task 1.
- Only `Classic` exists after this plan. Do not add Glass or Finder templates, palettes or settings.
- Big Picture (`Views/BigPicture*.cs`, `BladesHome.cs`, `XmbHome.cs`) is not touched.
- Brushes and the new tokens are referenced with `DynamicResource`, never `StaticResource`.
- Avalonia stays at 11.1.0. No new NuGet packages.
- Work on a branch named `chrome-themes`. Commit messages carry no `Co-Authored-By` trailer.
- Build: `dotnet build Cogas.csproj -c Debug`. Tests: `dotnet test Tests/Cogas.Tests/Cogas.Tests.csproj`.

## Review Focus

1. **Switching theme while the window is open.** After the refactor, picking another palette in Settings must still recolour the sidebar, bars and cards at once, including the parts that moved into control templates. Pinned in Task 5.
2. **Maximized window.** The 7 px inset applied in `MainWindow.axaml.cs` must still land on the right element once the grid is wrapped by shell parts. Pinned in Task 5.
3. **Sidebar resize and remembered width.** Dragging the splitter, restarting, and the min/max clamp must behave as before. Pinned in Task 5.
4. **A second window.** `AddGameWindow` and `LaunchOptionsWindow` opened after startup must carry the chrome class too. Pinned in Task 4.
5. **An unknown `--theme` or `--page` value** must fall back to the saved theme and Library, not crash. Pinned in Task 1.

---

### Task 1: Developer flags and the screenshot baseline

A way to prove "nothing moved", needed by every later task.

**Files:**
- Modify: `CommandLine.cs`, `App.axaml.cs`
- Create: `tools/shell-shots.ps1`
- Test: `Tests/Cogas.Tests/CommandLineTests.cs`

**Interfaces:**
- Produces: `CommandLineOptions.Theme` (`string?`), `CommandLineOptions.Page` (`string?`); script `tools/shell-shots.ps1 -Out <dir> [-Compare <dir>]`.

- [ ] **Step 1: Write the failing tests** in `CommandLineTests.cs`, following the existing tests there:

```csharp
[Fact]
public void ThemeAndPageAreParsed()
{
    var o = CommandLine.Parse(new[] { "--theme", "blueprint", "--page", "settings" });
    Assert.Equal("blueprint", o.Theme);
    Assert.Equal("settings", o.Page);
}

[Fact]
public void ThemeWithoutAValueIsIgnored()
{
    var o = CommandLine.Parse(new[] { "--theme" });
    Assert.Null(o.Theme);
}
```

(Match the real names of the parse method and options type in `CommandLine.cs`.)

- [ ] **Step 2: Run** `dotnet test Tests/Cogas.Tests/Cogas.Tests.csproj --filter CommandLineTests`. Expected: the two new tests fail to compile.
- [ ] **Step 3: Add the two options** to `CommandLine.cs`, and list them in `--help` under a "Developer" heading.
- [ ] **Step 4: Apply them in `App.axaml.cs` `BootAsync`.** `--theme` replaces `services.Settings.Theme` for this run only (never saved) via `ThemeCatalog.FindTheme`, which already falls back to the first theme for an unknown key. `--page` selects the nav item whose `Name` matches case-insensitively after the view model is built; no match leaves Library selected.
- [ ] **Step 5: Run the tests.** Expected: pass.
- [ ] **Step 6: Write `tools/shell-shots.ps1`.** For each of the nine theme keys in `ThemeCatalog` and each of the pages Library, Store, Deals, Wishlist, Storage, Profile, Settings: start `bin\Debug\net8.0\Cogas.exe --theme <key> --page <page>`, wait until the main window exists and 12 seconds have passed, capture the window's client area with `PrintWindow` (flag `PW_RENDERFULLCONTENT`) to `<Out>\<key>-<page>.png`, then close the process. With `-Compare <dir>`, load each pair with `System.Drawing`, and print per file the percentage of pixels whose channels differ by more than 8, plus the bounding box of the differing region. Exit code 1 if any file is over 0.5 %.
- [ ] **Step 7: Build and capture the baseline.** `dotnet build Cogas.csproj -c Debug`, then `tools\shell-shots.ps1 -Out <scratch>\baseline`. Expected: 63 PNG files. Open three of them and confirm they show the real window, not a black frame.
- [ ] **Step 8: Run the script against itself** (`-Out <scratch>\again -Compare <scratch>\baseline`). Expected: every file under 0.5 %. If cover art loading order pushes a file over, lengthen the wait until two untouched runs agree; that noise floor is what later tasks are measured against.
- [ ] **Step 9: Commit** `Add --theme and --page developer flags and a shell screenshot script`.

---

### Task 2: Sidebar ink tokens

**Files:**
- Create: `Models/ThemeTokens.cs`
- Modify: `Models/ThemeDefinition.cs`, `Services/ThemeManager.cs`, `App.axaml`, `Views/MainWindow.axaml`
- Test: `Tests/Cogas.Tests/ThemeTokensTests.cs`

**Interfaces:**
- Produces: `static class ThemeTokens { static IReadOnlyDictionary<string, Color> Brushes(ThemeDefinition theme); }`. The dictionary holds every brush key `ThemeManager.ApplyTheme` writes today (same keys, same alpha maths) plus the nine below.
- Produces: optional `ThemeDefinition` members `SidebarStrong`, `SidebarText`, `SidebarSoft`, `SidebarMuted`, `SidebarSubtle`, `SidebarDim`, `SidebarWash`, `SidebarWashStrong`, `SidebarFaint` (all `string?`, default null meaning the values below).

| Token | Default | Replaces literal |
|---|---|---|
| `SidebarStrong` | `#FFFFFF` | `#FFFFFF` on the sidebar and the About header band |
| `SidebarText` | `#D0E3DA` | `#D0E3DA` |
| `SidebarSoft` | `#A8BBB1` | `#A8BBB1` |
| `SidebarMuted` | `#7F9489` | `#7F9489` |
| `SidebarSubtle` | `#8FA89B` | `#8FA89B` |
| `SidebarDim` | `#5F7268` | `#5F7268` |
| `SidebarWash` | `#1AFFFFFF` | `#1AFFFFFF` |
| `SidebarWashStrong` | `#26FFFFFF` | `#26FFFFFF` |
| `SidebarFaint` | `#80FFFFFF` | `#80FFFFFF` |

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact]
public void EveryThemeProducesEveryKey()
{
    var expected = ThemeTokens.Brushes(ThemeCatalog.Themes[0]).Keys.OrderBy(k => k).ToArray();
    foreach (var theme in ThemeCatalog.Themes)
        Assert.Equal(expected, ThemeTokens.Brushes(theme).Keys.OrderBy(k => k).ToArray());
}

[Fact]
public void SidebarInkDefaultsToTheLiteralsItReplaces()
{
    var b = ThemeTokens.Brushes(ThemeCatalog.FindTheme("default"));
    Assert.Equal(Color.Parse("#D0E3DA"), b["SidebarText"]);
    Assert.Equal(Color.Parse("#7F9489"), b["SidebarMuted"]);
    Assert.Equal(Color.Parse("#1AFFFFFF"), b["SidebarWash"]);
}

[Fact]
public void ExistingAlphaTokensAreUnchanged()
{
    var b = ThemeTokens.Brushes(ThemeCatalog.FindTheme("default"));
    Assert.Equal(Color.Parse("#183327"), b["Accent"]);
    Assert.Equal((byte)(0.15 * 255), b["AccentMuted"].A);
    Assert.Equal((byte)(0.08 * 255), b["SidebarHover"].A);   // light palette
    Assert.Equal((byte)(0.10 * 255), ThemeTokens.Brushes(ThemeCatalog.FindTheme("harbor-night"))["SidebarHover"].A);
}

[Theory]
[InlineData("Views/MainWindow.axaml")]
[InlineData("App.axaml")]
public void SidebarInkLiteralsAreGone(string relativePath)
{
    var text = File.ReadAllText(Path.Combine(RepoRoot(), relativePath));
    foreach (var literal in new[] { "#D0E3DA", "#7F9489", "#A8BBB1", "#5F7268", "#8FA89B" })
        Assert.DoesNotContain(literal, text, StringComparison.OrdinalIgnoreCase);
}
```

`RepoRoot()` walks up from `AppContext.BaseDirectory` to the folder holding `Cogas.csproj`.

- [ ] **Step 2: Run** `--filter ThemeTokensTests`. Expected: compile failure.
- [ ] **Step 3: Create `ThemeTokens.Brushes`** by moving the colour decisions out of `ThemeManager.ApplyTheme` unchanged (including the `IsDark` branches and the Fluent text-control keys), and add the nine members and tokens. `ApplyTheme` becomes: set the theme variant, write every entry as a `SolidColorBrush`, then the `SystemAccentColor` block as it is today.
- [ ] **Step 4: Replace the literals** in `Views/MainWindow.axaml` and `App.axaml` with `{DynamicResource <token>}`, by the table above. `#FFFFFF` and the three white washes are replaced only where they sit on the sidebar or the About header band; scrims and shadows stay literal. Add the nine brushes to `App.axaml`'s resources with their defaults so the window is right before the theme is applied.
- [ ] **Step 5: Run the tests.** Expected: pass.
- [ ] **Step 6: Build, then** `tools\shell-shots.ps1 -Out <scratch>\t2 -Compare <scratch>\baseline`. Expected: exit code 0.
- [ ] **Step 7: Commit** `Move sidebar ink into theme tokens`.

---

### Task 3: Shape and elevation tokens

**Files:**
- Modify: `Models/ThemeTokens.cs`, `Services/ThemeManager.cs`, `App.axaml`, `Views/MainWindow.axaml`
- Test: `Tests/Cogas.Tests/ThemeTokensTests.cs`

**Interfaces:**
- Produces: `enum ChromeStyle { Classic }` in `Models/ChromeStyle.cs`.
- Produces: `ThemeTokens.Shape(ChromeStyle style)` returning `IReadOnlyDictionary<string, object>` of `CornerRadius`, `Thickness` and `BoxShadows` values.
- Produces: `ThemeManager.ApplyShape(ChromeStyle style)`, called from `ApplyTheme`.

| Token | Classic value | Used by |
|---|---|---|
| `RadiusControl` | 6 | `Button.Ghost`, `Icon`, `WindowCtrl`, `ViewToggle`, `SegText`, `SidebarAbout`, `CollectionHeader`, sync pill |
| `RadiusRow` | 8 | `Button.Modern`, `Accent`, `Play`, `Danger`, `Collection`, `Border.row`, nav items, text boxes, combo boxes |
| `RadiusTile` | 10 | cover tiles |
| `RadiusCard` | 12 | `Border.card`, overlay cards |
| `RadiusHero` | 14 | `Border.heroCard` |
| `RadiusFrame` | 16 | content card, About card |
| `RadiusFrameTop` | 15,15,0,0 | About header band |
| `ShadowFrame` | `0 4 24 #33000000` | content card |
| `ShadowOverlay` | `0 16 48 #66000000` | prompt overlays |
| `ShadowOverlayStrong` | `0 24 64 #80000000` | About card |
| `PadControl` | 14,8 | `Button.Modern` |
| `PadCard` | 20 | `Border.card` |

- [ ] **Step 1: Write the failing test:**

```csharp
[Fact]
public void ClassicShapeMatchesTodaysLiterals()
{
    var s = ThemeTokens.Shape(ChromeStyle.Classic);
    Assert.Equal(new CornerRadius(6), s["RadiusControl"]);
    Assert.Equal(new CornerRadius(8), s["RadiusRow"]);
    Assert.Equal(new CornerRadius(16), s["RadiusFrame"]);
    Assert.Equal(new CornerRadius(15, 15, 0, 0), s["RadiusFrameTop"]);
    Assert.Equal(BoxShadows.Parse("0 4 24 #33000000"), s["ShadowFrame"]);
    Assert.Equal(new Thickness(14, 8), s["PadControl"]);
}
```

- [ ] **Step 2: Run it.** Expected: compile failure.
- [ ] **Step 3: Implement `ChromeStyle`, `ThemeTokens.Shape` and `ThemeManager.ApplyShape`.** Add the same keys to `App.axaml` resources with the Classic values.
- [ ] **Step 4: Replace the literals** in `App.axaml` styles and `Views/MainWindow.axaml` with `{DynamicResource <token>}` by the table. A radius or padding that appears in a style not listed (for example 4 on `PillClear`, 3 on small covers) stays literal: it does not differ between chrome styles. Views other than `MainWindow.axaml` are not edited in this task.
- [ ] **Step 5: Run the tests,** then build and compare screenshots against the baseline. Expected: pass, exit code 0.
- [ ] **Step 6: Commit** `Add shape and elevation tokens`.

---

### Task 4: A theme names a chrome style, and windows carry it

**Files:**
- Create: `Services/ChromeHost.cs`
- Modify: `Models/ThemeDefinition.cs`, `Services/ThemeManager.cs`, `Views/MainWindow.axaml.cs`, `Views/AddGameWindow.axaml.cs`, `Views/LaunchOptionsWindow.axaml.cs`
- Test: `Tests/Cogas.Tests/ChromeHostTests.cs`

**Interfaces:**
- Produces: `ThemeDefinition.Chrome` (`ChromeStyle`, default `Classic`).
- Produces: `static class ChromeHost { static string ClassFor(ChromeStyle style); static ChromeStyle Current { get; } static event Action? Changed; static void Set(ChromeStyle style); static void Attach(Window window); }`.
- `ClassFor(ChromeStyle.Classic)` is `"chrome-classic"`. `Attach` adds the current class to the window, swaps it on `Changed`, and unsubscribes when the window closes. `ThemeManager.ApplyTheme` calls `ChromeHost.Set(theme.Chrome)` before writing tokens.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact]
public void ClassicMapsToItsClass() =>
    Assert.Equal("chrome-classic", ChromeHost.ClassFor(ChromeStyle.Classic));

[Fact]
public void EveryCatalogThemeIsClassic() =>
    Assert.All(ThemeCatalog.Themes, t => Assert.Equal(ChromeStyle.Classic, t.Chrome));

[Fact]
public void SetRaisesChangedOnlyWhenTheStyleDiffers()
{
    var raised = 0;
    void On() => raised++;
    ChromeHost.Changed += On;
    try
    {
        ChromeHost.Set(ChromeHost.Current);
        Assert.Equal(0, raised);
    }
    finally { ChromeHost.Changed -= On; }
}
```

- [ ] **Step 2: Run them.** Expected: compile failure.
- [ ] **Step 3: Implement `ChromeHost` and `ThemeDefinition.Chrome`,** and call `ChromeHost.Attach(this)` at the end of the three window constructors.
- [ ] **Step 4: Run the tests.** Expected: pass.
- [ ] **Step 5: Verify by running.** Build and start the app. With Avalonia DevTools (F12 in a Debug build), confirm the main window has class `chrome-classic`; open Add Game from the library and confirm that window has it too.
- [ ] **Step 6: Commit** `Give themes a chrome style and windows its class`.

---

### Task 5: Shell parts

The structural pieces of `MainWindow.axaml` become controls whose templates are chosen by the window's chrome class.

**Files:**
- Create: `Views/Shell/WindowBackdrop.cs`, `SidebarFrame.cs`, `ShellBar.cs`, `WindowButtons.cs`, `ContentFrame.cs`, `Views/Shell/ClassicChrome.axaml`
- Modify: `Views/MainWindow.axaml`, `Views/MainWindow.axaml.cs`, `App.axaml` (include `ClassicChrome.axaml`; move `WindowCtrl` and `WindowCloseCtrl` styles into it)

**Interfaces:**
- Consumes: `ChromeHost` (Task 4), the tokens from Tasks 2 and 3.
- Produces, all in namespace `Cogas.Views.Shell`:
  - `WindowBackdrop : TemplatedControl` — no properties.
  - `SidebarFrame : ContentControl` — hosts the existing sidebar grid as its content.
  - `ShellBar : TemplatedControl` — styled properties `Lead` (`object?`, the breadcrumb), `Status` (`object?`, the sync pill), `Buttons` (`object?`). Raises the routed event `DragRequested` from its background.
  - `WindowButtons : TemplatedControl` — styled property `IsWindowActive` (`bool`); events `MinimizeRequested`, `MaximizeRequested`, `CloseRequested`.
  - `ContentFrame : ContentControl` — hosts the bar and the page.
- `ClassicChrome.axaml` is a `Styles` file. Every selector starts with `Window.chrome-classic` and sets the `Template` of one part, so that a later `GlassChrome.axaml` can sit beside it without touching it.

Classic template values, moved verbatim from today's inline attributes:

| Part | Template |
|---|---|
| `WindowBackdrop` | one `Border`, `Background` = `BgSidebar` |
| `SidebarFrame` | a `Border` with transparent background presenting its content |
| `ContentFrame` | `Border` margin `0,8,8,8`, radius `RadiusFrame`, clip to bounds, `Bg0`, 1 px `Line`, shadow `ShadowFrame`, presenting its content |
| `ShellBar` | `Border` 48 high, `BgTopBar`, bottom 1 px `LineSubtle`; grid `*,Auto` with margin `20,0,12,0`; `Lead` left; right a horizontal stack, spacing 4, of `Status` (right margin 14) then `Buttons` |
| `WindowButtons` | the three existing buttons with their icons, sizes and tooltips |

- [ ] **Step 1: Create the five controls** with the properties and events above and no templates.
- [ ] **Step 2: Create `ClassicChrome.axaml`** with the five templates from the table, and include it from `App.axaml` after the existing styles.
- [ ] **Step 3: Rewrite the shell of `MainWindow.axaml`** to use the parts: `WindowBackdrop` as the first child of the root panel; `SidebarFrame` in column 0 wrapping the existing sidebar grid untouched; `ContentFrame` in column 1 containing a grid `Auto,*` with `ShellBar` (breadcrumb as `Lead`, sync pill as `Status`, `WindowButtons` as `Buttons`) and the page `ContentControl`. The `GridSplitter`, `RootGrid` name, and all overlays stay where they are.
- [ ] **Step 4: Rewire `MainWindow.axaml.cs`.** The brand header keeps `OnTitleBarPointerPressed`; `ShellBar.DragRequested` calls the same logic; the three `WindowButtons` events replace the three click handlers. The maximized 7 px margin still targets `RootGrid`.
- [ ] **Step 5: Build and compare screenshots** against the baseline. Expected: exit code 0.
- [ ] **Step 6: Verify the Review Focus items by running the app:**
  - In Settings, switch through three palettes including a dark one without saving: sidebar, bar, content card and window buttons all recolour at once.
  - Maximize and restore: no content is cut off at any edge, and the card's rounded corners are visible when maximized exactly as before.
  - Drag the sidebar to its minimum and maximum, close, reopen: the width is remembered.
  - Drag the window by the top bar and by the brand header; double-click each to maximize.
- [ ] **Step 7: Commit** `Split the main window shell into chrome parts`.

---

### Task 6: One page header and footer

**Files:**
- Create: `Views/Shell/PageHeader.cs`, `Views/Shell/PageFooter.cs`
- Modify: `Views/Shell/ClassicChrome.axaml`, and the header and footer borders in `Views/LibraryView.axaml` (lines 18, 1345), `StoreView.axaml` (17, 518), `DealsView.axaml` (15, 213), `WishlistView.axaml` (15, 153), `SettingsView.axaml` (33, 535), `StorageView.axaml` (55), `ProfileView.axaml` (15), and the About footer in `MainWindow.axaml` (612)

**Interfaces:**
- Produces: `PageHeader : ContentControl` and `PageFooter : ContentControl` in `Cogas.Views.Shell`. Each presents its content inside chrome supplied by the template; `Padding` is a normal property so each view keeps its own.
- Classic templates: `PageHeader` is a `Border` with `BgTopBar` and whatever bottom border that view's header has today; `PageFooter` the same with its top border.

- [ ] **Step 1: Read the seven headers and seven footers** and list, for each, its padding, border brush and thickness. If they are not all the same border, the difference becomes a class on the control (`PageHeader.flush` and so on), not a template per view.
- [ ] **Step 2: Create the two controls and their Classic templates.**
- [ ] **Step 3: Replace each header and footer `Border`** with the control, carrying its padding and grid position across, content untouched.
- [ ] **Step 4: Build and compare screenshots** against the baseline. Expected: exit code 0 across all seven pages.
- [ ] **Step 5: Run the full test suite.** `dotnet test Tests/Cogas.Tests/Cogas.Tests.csproj`. Expected: all pass.
- [ ] **Step 6: Commit** `Route page headers and footers through shared shell controls`.

---

### Task 7: Close-out

- [ ] **Step 1: Full comparison at 150 % scaling.** Set the display to 150 %, rebuild the baseline from the commit before this branch (`git stash` is not needed: check out `main` into a second worktree and build there), capture, and compare. Expected: exit code 0.
- [ ] **Step 2: Startup cost.** Run `Cogas.exe` three times on `main` and three on the branch with startup tracing on, as `Services/StartupTrace.cs` describes. Expected: time to first window within 5 % of `main`.
- [ ] **Step 3: Update `README.md`'s command-line section** with the two developer flags.
- [ ] **Step 4: Commit** `Document developer flags`.
