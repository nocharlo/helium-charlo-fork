# Changelog

A history of changes to Helium (charlo fork), from the original Navigator prototype to the current release.

## v0.3.5 — Architecture Consolidation

- Auxiliary actions in the Navigator context menu work while the game is running ([#13](https://github.com/nocharlo/helium-charlo-fork/issues/13#issuecomment-7195743163)). Play uses Playnite's native monitoring confirmation. Install, Remove and Uninstall keep their busy-state checks.
- Recent Activity groups update as games cross the seven-day boundary or the local calendar moves into another month or year.
- Simplified Navigator grouping, settings rollback, refresh and native theme integration. Existing setting values, layout and game actions are preserved.

### Validation

- The six C# suites and both Python suites passed for the final candidate. The Release packages passed integrity and OPSEC checks. Portable Playnite 10.65 confirmed auxiliary actions during gameplay and the native confirmation before starting a second instance. See [the performance and runtime record](NAVIGATOR-PERFORMANCE.md#final-v035-validation) for the measurements and remaining coverage.

## v0.3.4 — Navigator Refinements

- **Completion Status Indicators** add an optional color accent beside a game. Enable individual statuses in **Appearance → Customize indicators…** and choose from eight named colors or pick a custom color. Blue is the initial and reset color. Resetting colors preserves status visibility choices. The editor is available only while the feature is enabled. [#13](https://github.com/nocharlo/helium-charlo-fork/issues/13)
- **Dim uninstalled game icons** reduces their opacity to 65% while preserving title colors. The setting is off by default. [#14](https://github.com/nocharlo/helium-charlo-fork/issues/14)
- Redesigned the Navigation, Appearance, Organization, and Filters settings tabs. Related controls share a compact layout, and reorder controls appear when a mode is selected or a filter row is hovered or focused. Keyboard reordering is available with Alt + Up and Alt + Down.
- Truncated titles expand after a short hover delay or when focused with the keyboard. Icons retain their position and rows keep their height.
- Auxiliary custom game actions appear directly in the Navigator context menu. **Play** uses Playnite's native startup flow, and **Play…** signals when the configured actions guarantee a choice.
- Aligned native game menus with the Navigator's menu styling.
- Mouse Back returns from Full Details opened through the Navigator without a second step through Playnite's history. Closing the Grid Details Panel preserves a visible cover as the Grid changes width.
- Requires Playnite 10.65 or newer. Update the theme and extension together. Existing component IDs and settings are preserved.

### Validation

- The final Settings revision passed 447 organization, Settings, and WPF checks, 54 filter checks, and the settings persistence suite. The Release build completed with zero errors and warnings. Package validation and the artifact OPSEC scanner passed.
- The maintainer reported passing portable Playnite acceptance for status colors and visibility, persistence after restart, Reset Colors, the narrow Appearance layout, and mouse and keyboard reordering with saved order. The maintainer also confirmed manual execution of custom game actions.
- Earlier portable validation covered the physical Mouse Back button, truncated title expansion, and Grid anchoring on Escape and the native close button. Alternative display scaling and large real libraries remain outside that coverage.

### Maintenance

- Renamed the Navigator source folder, C# project, namespace, and plugin class without changing the extension ID, packaged DLL, theme bindings, or settings location.
- Updated the active documentation index and archived the v0.3.0 validation record.

## v0.3.3 — Navigator Controls

- Move Library Filters by its title and resize it from the bottom-right corner. The Navigator remembers the position and manual size and offers automatic sizing in Filters settings.
- The Library Filters launcher highlights while the popup is open and closes it on a second click.
- Escape returns to Grid from Full Details opened through the Navigator, using the same selection and scroll restoration as Home.
- In Grid with the Details Panel open, Escape clears the current selection and closes the panel so covers use the full Grid width. Use Up or Down in the Navigator to resume browsing.
- Up and Down navigate visible Navigator rows. Left and Right collapse and expand the focused group.
- Game titles retain their installed or uninstalled color on hover and selection. Favorite stars are easier to see at the same row height.
- The Navigator game menu offers Play or Install for the chosen game. Edit Game and the Navigator's F3 shortcut open Playnite's native editor on hosts with SDK 6.13 or later.
- Set Category toggles individual category memberships, and Set Completion Status selects or clears the game's status using Playnite's library metadata. A selected game that moves to another Navigator group is revealed there if it still matches the active filters.
- The Navigator game menu can add or remove a favorite and hide or unhide a game.
- Game actions reuse the active Playnite theme's menu icons.
- The game menu offers web links and delegates shortcuts, installation folders, install size, local manuals, and removal to Playnite where available.
- Opening a Navigator game menu outlines its target while preserving the Grid selection and scroll position. Remove and Uninstall use distinct icons.
- Mouse Back dismisses Navigator menus and popups or uses the same Grid and Details navigation as Escape.
- Installed library games can use Playnite's native uninstall action. Compatible actions from loaded extensions appear under Extensions.

### Validation

- The Release build completed without errors or warnings. All 378 targeted automated checks and all 14 maintainer acceptance scenarios passed.
- In portable Playnite, the first context menu after restart was detected in 519 ms with 1,250 total games and 472 ms with 2,500. Three subsequent openings at each size ranged from 431 to 501 ms. Right-click preserved Grid selection and scroll in both cases.
- Timings include automated input and accessibility detection. Synthetic entries had no artwork or provider integrations, and each library size had one restart sample. These results cover the tested setup.

### Known limitations

- Manually configured auxiliary game Actions can be listed through the Playnite 10 SDK but cannot currently be executed individually through its public API. Navigator does not reproduce Playnite's internal Action executor. See [Playnite #2943](https://github.com/JosefNemec/Playnite/issues/2943) for the upstream SDK request.

## v0.3.2 — Library Filters & Native Organization

### Added

- Added optional synchronization from Sort & Group to Playnite for compatible sorting, sort direction, and grouping changes.
- Added Navigator settings for hiding and reordering filter fields and groups. Active conditions on hidden fields remain accessible through their chips.

### Changed

- Replaced Advanced Filters with Library Filters, a floating workspace with 27 native Playnite filter fields. Search by field or value, select multiple metadata values, and load long lists in batches.
- Organized the workspace into five groups across one, two, or three columns. The popup grows as sections expand and scrolls at its height limit.
- Added removable chips for active filters. Clear filters clears conditions managed by the workspace while preserving unrelated native conditions and Playnite's AND/OR filter mode.

### Fixed

- Restore the selected game after supported native regrouping and sorting changes when it still matches the filters.
- Preserve selection when switching between Grid and Full Details. Reveal the selected game after it moves to another Navigator group.

## v0.3.1 — Navigator Organization & Customization

Expanded the Navigator's independent library organization and made its controls and settings easier to customize.

### New features

- Expanded grouping and sorting options without changing Playnite's native Grid organization.
- Added searchable settings for choosing which grouping and sorting modes are visible and arranging their order.
- Redesigned Sort & Group with compact dropdowns, keyboard type-ahead, and contextual sort direction controls.
- Reorganized Navigator settings into Navigation, Appearance, and Organization, with responsive organization panels.

### Improvements and fixes

- Name sorting now respects Playnite's `SortingName` while displaying the original game title.
- Improved group ordering and handling of games with missing metadata.
- Made game rows more compact with clearer icons, without reducing text size.
- Refined Recent Activity's existing Hybrid and Detailed modes, including their descriptions and independent sorting within chronological groups.
- Improved settings persistence, migration compatibility, and list projection reliability.

### Known limitation

- Moving a selected game to another category or group updates its position in the list, but the Navigator may not automatically scroll to reveal it.

---

## v0.3.0 — Navigator Experience

This update brings together the major Navigator improvements developed since v0.2.7. The focus is on making library navigation more flexible, with better organization controls, easier access to filters, and tighter integration with Playnite's native views.

### New features

- **Unified Home button:** Replaced the previous navigation controls with a single Home button that returns to the native Grid while preserving the selected game.
- **Sort & Group:** Added a dedicated popup for organizing the Navigator independently of the Grid.
  - Group by Playnite's native organization, Series, Category, or Platform.
  - Sort by Playnite's current order, Name, Last Played, Playtime, or Release Date.
  - Switch between ascending and descending order.
- **Advanced Filters:** Added a sidebar panel for filtering games using Playnite's existing library metadata, including favorites, libraries, platforms, genres, categories, tags, and completion status.
- **Ready to Play:** Added a shortcut for showing installed games.
- **Recent Activity:** Integrated the existing Hybrid and Detailed activity modes into the new Navigator controls.

### Improvements and fixes

- Improved synchronization between Navigator, Grid, Grid Details Panel, and Full Details View.
- Preserved the selected game when switching views or returning to the Grid.
- Fixed selected-game visibility after changing the Navigator's sorting or grouping.
- Improved scroll handling when revealing the selected game.
- Added Escape key support for closing the Sort & Group popup.
- Improved compatibility between Navigator search, Advanced Filters, and Playnite's native filters.
- Preserved sidebar width, organization preferences, and other Navigator settings across restarts.
- Refined the Navigator header and its controls for a more consistent layout.

### Testing and compatibility

Tested in both portable Playnite and a regular Playnite installation, including navigation, organization, filtering, selection synchronization, settings persistence, and extended use.

Automated tests cover the underlying sorting, grouping, refresh, filter composition, and settings logic. Some Advanced Filters interactions still need additional verification in different Playnite configurations.

This release focuses on the Navigator. A broader redesign of the Grid and Details views is not included.

---

## v0.2.8 — Navigator Header & Advanced Filters

*Unreleased development version — incorporated into v0.3.0.*

This development milestone introduced the first version of the Navigator controls that would later become part of Navigator Experience.

### Changes

- Added a compact Navigator header with shortcuts for Grid, Recent Activity, and installed games.
- Introduced an Advanced Filters panel connected to Playnite's existing global filter system.
- Added the ability to combine metadata filters with the Navigator's local game search.
- Designed the filtering controls to work without modifying saved user presets.
- Preserved existing grouping options and Navigator preferences.

These changes were refined and included in v0.3.0 rather than released separately.

---

## v0.2.7 — Recent Activity

Introduced a new way to browse the library based on when games were last played.

### New features

- **Recent Activity:** Added chronological grouping using Playnite's Last Activity data.
- **Hybrid mode:** Organizes recent activity into more detailed time periods while grouping older activity by year.
- **Detailed mode:** Provides a more granular month-by-month history.
- Added independent expanded and collapsed group states for each activity mode.

### Improvements and fixes

- Preserved compatibility with native Playnite filters and Navigator search.
- Maintained game selection and Reveal Selected Game behavior when using chronological groups.
- Improved chronological ordering across activity groups.
- Standardized month labels in English, regardless of whether Windows uses Portuguese or English regional settings.
- Improved group-state persistence when switching between activity modes.

---

## v0.2.6 — Navigator Essentials

Focused on making the Navigator more consistent with Playnite's library organization while improving responsiveness and preserving navigation state.

### New features

- Added favorite indicators and distinct styling for installed and uninstalled games.
- Expanded support for native Playnite grouping, including Rating and Completion Status.
- Added handling for custom rating groups and games without ratings.

### Improvements and fixes

- Updated the Navigator to follow Playnite's filtered game order when using native organization.
- Kept Navigator-specific grouping independent from the Grid.
- Improved refresh behavior to avoid unnecessary rebuilding when only visual game properties change.
- Updated existing rows when favorite or installation status changes.
- Improved preservation of the selected game, scroll position, and expanded groups during library updates.
- Improved compatibility with native sorting, presets, and changes between Grid and Details.
- Strengthened refresh logic to handle changes in filtered game order without losing the current navigation context.

### Technical changes

- Added dedicated refresh-decision logic and automated tests for common library update scenarios.
- Improved synchronization between the Navigator's presentation and Playnite's current library state.

---

## v0.2.5 — Architecture Foundation

A behind-the-scenes update focused on making the Navigator easier to maintain, test, and extend without changing its established behavior.

### Technical changes

- Introduced `NavigatorProjection` to handle game ordering, search matching, grouping, and row counts outside the UI.
- Introduced `NavigatorPresentation` to manage game rows and icon presentation.
- Added a bounded icon cache to reduce unnecessary image processing.
- Introduced `LibraryStateAdapter` to centralize access to Playnite's library and view state.
- Reduced dependencies between the Navigator's interface and its underlying logic.
- Added automated tests for projection and library organization behavior.

### Testing and stability

- Added an isolated portable Playnite environment for testing changes without affecting a regular installation.
- Added repeatable build, package validation, deployment, backup, and rollback procedures.
- Verified compatibility with existing Navigator settings, theme and extension identifiers, and native Playnite commands.
- Tested selection synchronization, search, grouping, Grid/Details navigation, and preference persistence.

This version established the technical foundation for the features introduced in later releases.

---

## v0.2.4 — Stability Hotfix

Focused on fixing navigation inconsistencies and improving the handling of mouse interactions and saved settings.

### Fixes

- Fixed an issue where selecting a game from the Navigator could unexpectedly return Full Details View to the Grid.
- Improved mouse interaction handling to distinguish intentional clicks from dragging or releasing over a different row.
- Added safeguards against unwanted navigation triggered by interactive elements inside game rows.
- Improved keyboard context-menu handling so actions target the selected game.
- Fixed an inherited tooltip translation issue.

### Reliability

- Improved recovery from unreadable Navigator settings.
- Added backup handling before replacing corrupted settings.
- Changed settings saves to use a temporary file and a backup of the previous configuration.
- Preserved the existing theme layout, artwork, integrations, and navigation preferences.

**Known limitation:** Two uncommon mouse drag-and-release interactions remained unresolved in this version.

---

## v0.2.3 — Navigator Stabilization

Established a more reliable baseline for the Navigator and expanded its integration with Playnite's native views.

### Features and improvements

- Stabilized the searchable, scrollable game list alongside Grid and Details.
- Improved synchronization between the selected Navigator entry and Playnite's selected game.
- Added independent click behavior settings for Navigator entries and Grid covers.
- Added support for opening either Full Details View or the Grid Details Panel through configurable actions.
- Improved returning to the Grid while preserving the selected game and restoring scroll position when appropriate.
- Improved sidebar resizing and collapse behavior.
- Added a floating control for reopening the Navigator when collapsed.
- Improved compatibility with window resizing and Playnite's native List View.
- Migrated earlier navigation settings to the updated configuration format.

The existing KKCD artwork, layouts, and theme integrations were retained.

---

## v0.1.0 — Initial Release

The first working version of Helium Hybrid, combining the Helium KKCD theme with a custom Navigator extension.

### Initial features

- Added a Steam-inspired game sidebar alongside the existing cover Grid.
- Introduced a searchable and scrollable game list with icons.
- Added basic game grouping and expandable sections.
- Implemented two-way selection synchronization between the Navigator and Playnite.
- Added sidebar resizing and collapse controls.
- Provided separate theme (`.pthm`) and extension (`.pext`) installers.

This release established the original concept: keeping a navigable game list visible while browsing Playnite's library views.

---

## Early Development Builds

Several local iterations were created between the initial release and v0.2.3, exploring navigation behavior, layout, resizing, selection synchronization, and settings persistence.

The working v0.2.2 build served as the foundation for v0.2.3. These intermediate builds were not published as separate stable releases.

---

For installation instructions, current features, known limitations, and project information, see the [README](../README.md).
