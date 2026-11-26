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

The first M2 change should characterize the menu with these cases, then delegate construction while keeping the existing order and timing of calls. Row presentation is a separate change. WPF gesture routing, context highlight, selection and deferred view work remain the responsibility of the Navigator control during these extractions.
