# StreamDecker roadmap

A replacement editor for Elgato Stream Deck profiles. Plugin installation and the Marketplace stay with the stock app.

## Done

- **Phase 1 — Read-only viewer.** Loads the live `ProfilesV3` store, profile tree (Device → Profile → Pages → Folders), editor tabs that split into columns, deck grid with key images and titles, read-only inspector.

- **Phase 2 — Editing and apply.** Multi-select (click, ctrl/shift, marquee), drag-move with swap, cut/copy/paste/delete across pages, profiles and devices (folders are copied with their contents). Paste appearance only / settings only. Appearance inspector with multi-select editing. Undo/redo. Apply with a backup zip of the touched profiles and a Stream Deck restart; pages Stream Deck changed since load are flagged before they are overwritten.

## Planned

- **Phase 2 leftovers.** Dragging keys between tabs. Noticing changes on disk while editing, not only at Apply. Copy/paste through the Windows clipboard so it works between StreamDecker windows.
- **Phase 3 — Action library and settings.** Sidebar of actions from installed plugins with search, drag onto keys. Default action icons. JSON settings editor. Native forms for common built-in actions.
- **Phase 4 — Profile management.** Create, rename, duplicate, delete and reorder profiles, pages and folders; app-linked profiles.
- **Phase 5 — Hosted plugin Property Inspectors** in WebView2 against an emulated Stream Deck websocket.
- **Phase 6 — Remaining parity and extras.** Multi-action / Key Logic editor, encoders and dials, import/export of `.streamDeckProfile` / `.streamDeckAction`, bulk tools (find/replace in titles and settings, restyle many keys).

## How Stream Deck treats external edits

Measured on Stream Deck 7.6.1 against the live store.

- `StreamDeck.exe --quit` exits gracefully within a few seconds and writes nothing to `ProfilesV3`.
- On startup the app rewrites about 157 manifests with identical content, and may change a page it is displaying.
- An edit made while the app is closed survives startup.
- An edit made while the app is running survives a quit and the next startup, provided the app did not save that page in between. The app's in-memory copy stays stale until it restarts.
- A new `.sdProfile` folder is left untouched on disk and is not added to the registry profile order (`ESDProfilesSorting`).
- Apply sequence that follows from this: quit → back up → write → start with `--runinbk`.

## Experiments

- **Apply without restarting Stream Deck.** The app imports `.streamDeckProfile` and `.streamDeckAction` files while running. Test whether StreamDecker can export its changes in one of those formats and have the app take them in — and whether that can update an existing profile in place rather than adding a copy. If it works, it replaces the quit/relaunch step of Apply.

## Feature ideas

- **Follow device.** A toggle next to the device name on an editor tab; when on, the tab tracks whichever profile and page is currently showing on that device.
