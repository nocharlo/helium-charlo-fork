# Navigator context menu diagnostics

The baseline for the v0.3.5 consolidation is `8488b4ef1015aeec2c1e444aa4e884d7a092dc8e`. It includes the rewritten main history and the two subsequent README commits. M1 adds an opt-in probe. Menu entries, action dispatch and navigation still follow the existing paths.

## Reproduce a menu run

1. Build the Navigator DLL with the SDK pinned in the project. Record the source commit, DLL SHA-256, Playnite version, enabled add-ons, library counts, display scale and window size.
2. Use the existing identified portable Playnite and its backup/deployment harness. Use synthetic records created through Playnite's database API, with a unique fixture identifier and a cleanup action that removes only those records. Record both database size and the Navigator result count. If a portable already contains more than 250 games, label a search yielding 250 fixture rows as a 250-result workload and report the underlying database size.
3. Set `HELIUM_NAVIGATOR_MENU_TIMING=1` in the shell that starts portable Playnite. The process writes one timing line per completed sample to `extensions.log`. With the variable unset the probe collects no samples. The timing payload contains an ordinal and durations, without game identifiers, resource keys, plugin names or paths.
4. At each size, restart the process and let the Navigator settle. In a flat list sorted by name, search for the fixture prefix and use the first synthetic row as the common target. Record the first context menu after restart as cold. Dismiss it with Escape and record separate warm reopens on the same row. Keep the native Grid selection unchanged and skip any sample in which the intended menu does not appear. Remove the fixture records and restore the prior portable build after the run.
5. For a larger comparison, use at least five independent restarts and 30 warm openings per workload. Record a fixed-rate screen capture with a synchronized input marker if measuring time from physical release to first visible pixels. Record the interval between the opening command and accessibility detection separately. It includes automation and observation latency, so it cannot substitute for the visible-frame measurement.

| Field | What it times |
|---|---|
| `targetMs` | Finding the row under the pointer or the selected occurrence for keyboard invocation |
| `metadataMs` | Target game lookup and enumeration and sorting of category and completion-status choices |
| `nativeActionsMs` | Launch availability and label, auxiliary action snapshot, native command lookup, availability and enable state, including any checks for existing files |
| `extensionActionsMs` | Calls to providers and materialization of the action sequences returned by them |
| `iconsMs` | Theme resource lookup, creation and assignment of menu icons |
| `constructionAndUpdatesMs` | Handler remainder after subtracting the timed spans. It includes work such as building and inserting menu items, resolving links and updating separators. |
| `handlerMs`, `wpfOpenMs`, `openedToFrameMs` | Routed opening handler, delay from its end to WPF `Opened`, then delay to the first rendering callback on that dispatcher |
| `routedToFrameMs` | Interval from entry into the handler to that callback. It excludes travel of the input to the handler and does not verify screen presentation. |

Compare sparse fixtures separately from libraries with extensive metadata, artwork, file checks and third-party extensions. In particular, little time spent inside provider calls in a sparse fixture does not rule out a slow provider in another environment.

## Contracts to characterize before extraction

- A right-click on B can open B's actions while A remains selected in the Grid at the same scroll position. Keyboard invocation targets the selected row regardless of the pointer. The context highlight clears when the menu closes.
- Keep menu ordering, availability, labels, separators and native execution. Play keeps Playnite's action picker. Auxiliary actions revalidate a changed action list before dispatch. Plugin actions carry the correct game identity and a failed provider does not suppress the remaining providers.
- Preserve the distinction among passive refresh, explicit reveal and intentional neutral selection. A newly selected game takes precedence over pending restoration. A game excluded by the active filter stays excluded. Multiple row occurrences can represent one game.
- Preserve popup and focus precedence for Escape and Mouse Back. A native view change produces only one navigation transition. Replaced host controls cannot receive commands or events through stale references.

## v0.3.5 consolidation checkpoints

- M0 baseline: `8488b4e`. M1 development probe: `4072809`.
- M2: `c224162` removes the hidden grouping selector, shares the settings copy implementation, and moves filter/group tests onto production inputs. Six C# suites and both Python suites passed.
- M3 (`fe1edff`): native sequence drives refresh; membership is still classified in diagnostics. Recent Activity and Last Played use the existing refresh tick to observe time boundaries. Focused cases cover the inclusive seven-day limit, year rollover and future timestamps. Six C# suites and both Python suites passed.
- M4 (`f3cca9b`): WPF rows take ownership of projected data. Incremental comparison no longer reconstructs a projected object for each existing occurrence. The view retains one additional object header and reference per occurrence versus the old flattened row; total retained memory was not profiled.
- M5 (`d8463e4`): the current Grid view, list part and native command bridge share lookup paths. The static package check verifies part names, expected XAML element types and native command bindings. No template parts are cached across view replacements.
- M6 (`a9a49d9`): the management separator uses explicit menu item membership. Composition remains in the control because the available timing samples do not justify an optimization or a separate owner for live menu state.
- M7: .NET SDK 10.0.401 ran the .NET analyzers against the unchanged net462/C# 7.3 target using temporary CA1502 and CA1851 warning settings. CA1502 flagged Refresh (56), ConfigureGameActions (50), HandleNavigatorArrow (37) and NativeSelectionChanged (30). CA1851 emitted no findings in this probe. Normal builds retain the existing analyzer configuration.
- Candidate version metadata follows the two manifests and DLL file version. The CLR assembly identity remains HeliumCharlo, version 0.3.4.0, as required by the consolidation scope.
- Runtime follow-up: with desktop control available, use the existing 10,000-game fixture to run the paired comparison and candidate smoke checks. Then remove the synthetic records through the fixture's Playnite command and restore the previous portable build and fixture script using their backups.

### M1 reference measurements

In portable Playnite 10.65, searched for the fixture prefix and opened the same synthetic row once after process restart and three more times. Times are milliseconds from the routed handler to the next rendering callback. They are not physical click-to-pixel measurements.

| Database / Navigator search results | Cold | Warm median | Warm samples |
|---|---:|---:|---|
| 669 / 250 | 91.297 | 22.542 | 31.293, 22.542, 22.385 |
| 2,500 / 2,081 | 530.557 | 34.533 | 34.533, 34.326, 36.448 |
| 10,000 / 9,581 | 71.822 | 36.352 | 54.118, 36.352, 34.751 |

At 2,500 the cold sample included 272.181 ms in the handler (264.109 ms residual) and 254.738 ms to WPF Opened. A single outlier does not locate a bottleneck or establish scaling. At 10,000 a diagnostic window recorded 43 checks, 40 skipped and 3 rebuilds (8.34 ms average over all checks). Two observed direction changes rebuilt in 46.27 and 40.87 ms with unchanged membership. Adding 7,500 fixture games in the same session produced a 28.02 ms refresh with membership and order both changed. That measurement excludes generating and writing the records.

### Runtime follow-up

On the original v0.3.5 candidate, the native Grid/Details round trip preserved selection and viewport; a favorite change logged one visual occurrence; editing a synthetic title and last-played date refreshed the correct row and moved it between activity buckets. Completion Status grouping survived restarting the portable instance. These observations precede the action-only correction.

| Database / search results | Reference cold / warm median (ms) | Original candidate cold / warm median (ms) |
|---|---:|---:|
| 669 / 250 | 91.297 / 22.542 | pending |
| 2,500 / 2,081 | 530.557 / 34.533 | 69.012 / 34.284 |
| 10,000 / 9,581 | 59.134 / 35.634 (repeat, 1 cold + 7 warm) | pending |

The original candidate at 2,500 included 1 cold + 8 warm openings; the reference included 1 + 3. The earlier 10,000 reference series above remains valid. The 2,500 cold outlier is retained and its cause remains unknown. In an isolated x64 .NET Framework retained-row probe, reference rows retained 152 bytes per occurrence versus 184 bytes for the candidate (seven samples at both 10,000 and 30,000 rows). This is not a whole-application memory measurement.

### Running-game action parity

Playnite 10.65 native GameMenu invokes independent ActivateAction for auxiliary actions; its MainViewModelBase.StartGame command owns the confirmation before canceling an already-running or launching game's monitoring and restarting gameplay. The SDK StartGame path directly calls PlayGame, which rejects running/launching games. Sources: [native menu](https://github.com/JosefNemec/Playnite/blob/10.65/source/Playnite.DesktopApp/Controls/Menus/GameMenu.cs), [native view model](https://github.com/JosefNemec/Playnite/blob/10.65/source/Playnite/ViewModels/MainViewModelBase.cs), [executor](https://github.com/JosefNemec/Playnite/blob/10.65/source/Playnite/GamesEditor.cs).

Portable reproduction before correction: the native auxiliary action launched the synthetic marker process while the timer game displayed Running. Navigator offered the same action but its busy guard prevented execution. Native Grid Play offered the monitoring confirmation; No was selected. The correction uses a dedicated native StartGameCommand binding, preserves the stale auxiliary action-list checks, and retains busy guards for install/remove/uninstall. A missing native bridge retains idle SDK Play and blocks busy Play. Location, manual, shortcut and size commands keep their existing predicates and native CanExecute checks. Runtime validation of the corrected candidate is required before publication.
