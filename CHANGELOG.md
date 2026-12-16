# 0.25.0 <small>2026-12-16</small>

## 💅 Improvements
- Added full-size previews for uploaded images in standalone forms and forms opened from report dialogs.

## 🐛 Bug Fixes
- Fixed the report editor so hiding a column removes its edits and Clear resets all edits for the selected columns while preserving their visibility.

## ⬆️ Dependencies
- Updated to Transformalize `2.0.0-preview.1` and bundled Content Permissions `1.1.1` from source for Orchard Core 3.0.1.

## 🔒 Security
- Pinned updated versions of MySqlConnector, HtmlSanitizer, Microsoft.Identity.Web, Microsoft.Bcl.Cryptography, and SixLabors.ImageSharp.

<!-- CHANGELOG_BOUNDARY -->

# 0.24.0 <small>2026-11-25</small>

## 💅 Improvements
- Added **Codex** to the admin Bootswatch theme selector: a custom Bootstrap 5.3.8 style with warm neutral surfaces, teal accents, system fonts, and coordinated light and dark modes.
- Styled forms, report tables, menus, and dialogs with clear keyboard focus and validation states. Included responsive layouts, RTL stylesheets, and print styling. Codex assets are bundled locally, including when CDN delivery is enabled.

## 🛠️ Maintenance
- Added pinned Sass and RTL build tooling, a component preview using the existing report/form styles, and [Codex theming documentation](src/OrchardCore.BootswatchTheme/THEMING.md). Generated CSS is included so deployment does not require Node.js.

## 🐛 Bug Fixes
- Exposed Orchard's Light, Dark, and Auto appearance selector in the Bootswatch frontend navbar; the inherited selector was only rendered for TheTheme itself.

<!-- CHANGELOG_BOUNDARY -->

# 0.23.2 <small>2026-10-22</small>

## 🐛 Bug Fixes
- Kept the Bootswatch theme footer below report data so it cannot cover table rows. The footer stays at the bottom of short pages and expands to fit wrapped or multi-line content, including when using the default Bootstrap style.

<!-- CHANGELOG_BOUNDARY -->

# 0.23.1 <small>2026-10-22</small>

## 💅 Improvements
- Added a Map style selector to report maps with Streets, Satellite + streets, Satellite, Outdoors, Light, and Dark. Switching styles preserves the current zoom and location and restores report points without fetching the report again.

## 🐛 Bug Fixes
- Matched report facet dropdown indicators to the Action button's Bootstrap caret and prevented the indicators from shrinking in narrow columns.
- Prevented duplicate map popup handlers after refreshes and kept report points visible when data arrives during a map style change.
- Kept the map style selector separate from report filtering and Clear actions.

<!-- CHANGELOG_BOUNDARY -->

# 0.23.0 <small>2026-10-21</small>

## 💅 Improvements
- Replaced legacy jQuery report and form scripts with htmx, Stimulus controllers, and shared Razor partials. Report filtering, sorting, and paging now refresh the report without reloading the page; form validation refreshes fields while Submit and Run use regular browser form submissions.
- Unified form, task-review, and bulk-action interactivity, including focus handling, unsaved-change prompts, uploads, maps, device location, and address selection.
- Replaced legacy date and report selection widgets with Flatpickr calendars and searchable, keyboard-accessible selection menus; removed unused JavaScript and CSS assets.

## 🐛 Bug Fixes
- Updated the Bootswatch theme to Font Awesome 7 to match OrchardCore's login markup and fix the animated missing-icon placeholder beside Log in.
- Preserve typed values and show inline feedback when parameter conversion or validation fails, and prevent stale validation responses from overwriting newer edits or selected uploads.
- Keep page-size preferences and repeated filters consistent across reports, charts, maps, calendars, and exports, while removing empty filters, wildcards, and default page sizes from generated URLs.
- Serialize upload responses safely so quotes and special characters produce valid JSON.

## 🛠️ Maintenance
- Added client and server regression coverage and a [client interactivity guide](docs/client-interactivity-guide.md).
- Simplified feature-branch Docker CI to build natively with Docker's bundled BuildKit, avoiding a separate builder-image pull.

<!-- CHANGELOG_BOUNDARY -->

# 0.22.0 <small>2026-09-16</small>

## 💅 Improvements
- Added end-to-end asynchronous streaming for report, task, form, custom transform, and log-writer pipelines, with request cancellation propagated throughout execution.

## ⬆️ Dependencies
- Updated all OrchardCore packages to 3.0.1 and Transformalize packages to 1.5.0, with `Transformalize.Provider.CsvHelper.Autofac` at 1.5.1.

## 🐛 Bug Fixes
- Fixed streamed CSV exports failing when ASP.NET Core disallows synchronous response-body I/O.

## 🔒 Security
- Removed the direct `SQLitePCLRaw.bundle_e_sqlite3` overrides now that OrchardCore 3.0.1 includes a fixed native SQLite library and Transformalize 1.5.0 carries its own compatible SQLite bundle.
- Pinned `AngleSharp` to 1.8.1 in the site application to resolve **CVE-2026-54570** (`GHSA-pgww-w46g-26qg`), which affects the 1.4.0 version resolved by OrchardCore 3.0.1.

<!-- CHANGELOG_BOUNDARY -->

# 0.21.1 <small>2026-07-24</small>

## ⬆️ Dependencies
- Updated `Transformalize.Container.Autofac` (1.4.2 → 1.4.4) and `Transformalize.Transform.Geography` (1.0.0 → 1.4.4) to pick up the updated `Distance` transform from the main Transformalize and Geography libraries.

## 🛠️ Maintenance
- Cleared the nullable-reference warnings (CS8618) in `PipelineViewModel` by marking the always-initialized `Link` and `Glyphicon` properties `required` and typing the null-checked `_label`/`_title` backing fields as nullable.

<!-- CHANGELOG_BOUNDARY -->

# 0.21.0 <small>2026-06-22</small>

## ⬆️ Dependencies
- Upgraded to **OrchardCore 3.0.0** (from 2.2.1). Addressed breaking changes:
  - `OrchardCore.Contents.Permissions.EditContent` moved to `OrchardCore.Contents.CommonPermissions.EditContent` (updated across the affected views).
  - `FileSystemStore` now requires an `ILogger<FileSystemStore>` constructor argument (`CustomFileStore` and its registration in `Startup`).
- Removed the obsolete pinned package overrides (AngleSharp, HtmlSanitizer, Microsoft.Extensions.Http.Resilience, Microsoft.AspNetCore.Authentication.OpenIdConnect) now that OrchardCore 3.0.0 ships compatible versions.
- Aligned shared dependencies with OrchardCore 3.0.0 (NodaTime 3.3.2, Microsoft.NET.Test.Sdk 18.6.0, Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation 10.0.8).
- Updated Transformalize packages to 1.4.3.

## 🔒 Security
- Pinned `SQLitePCLRaw.bundle_e_sqlite3` to `3.0.3` to resolve **CVE-2025-6965** (high-severity SQLite memory-corruption). The transitive 2.1.x native bundle (`SQLitePCLRaw.lib.e_sqlite3`) is deprecated with no fixed release; 3.0.3 uses the patched `SourceGear.sqlite3` (≥ 3.50.4.5).

<!-- CHANGELOG_BOUNDARY -->

# 0.20.4 <small>2026-05-15</small>

## 💅 Improvements
- Upgraded the XML arrangement editor from CodeMirror 5 to CodeMirror 6.
- The editor search is now an inline panel (Ctrl-F / ⌘F) with next/previous/replace buttons.
- Fullscreen mode uses the native browser Fullscreen API (⛶ button, Esc to exit).
- Save shortcut works cross-platform: Ctrl-S on Windows/Linux, ⌘S on Mac.
- Autocomplete triggers on typing `<` in addition to Ctrl-Space.

<!-- CHANGELOG_BOUNDARY -->

# 0.20.3 <small>2026-05-08</small>

## 🐛 Bug Fixes
- Fix `Task/Review` not hiding nav and footer when displayed in a modal.
- Fix shared `Log` view not hiding nav/footer, not showing a Close button, and reserving excess vertical space when displayed in a modal.
- Fix README gif path after `samples` folder was relocated out of `App_Data`.

<!-- CHANGELOG_BOUNDARY -->

# 0.20.2 <small>2026-05-05</small>

## 🐛 Bug Fixes
- Change numeric input `step` from `0.0000001` to `any` to prevent spurious Parsley validation errors on decimal values.

<!-- CHANGELOG_BOUNDARY -->

# 0.20.1 <small>2026-04-30</small>

## 💅 Improvements
- Parameters with an `env` attribute now automatically read their default value from the corresponding environment variable, but only when the caller has not already supplied a value for that parameter. Read more about it [here](./docs/environment-variables.md).

<!-- CHANGELOG_BOUNDARY -->

# 0.20.0 <small>2026-04-29</small>

## 💅 Improvements
- Updated `Transformalize.Provider.Ado.Autofac` and `Transformalize.Provider.PostgreSql.Autofac` to 1.1.0.
- Updated sacramento-crime sample to use `specifykind(utc)` transform on the `cdatetime` field.

<!-- CHANGELOG_BOUNDARY -->

# 0.19.3 <small>2026-04-29</small>

## 🐛 Bug Fixes
- Add forwarded headers middleware to `Site/Program.cs` so that links (e.g. download URLs) are
  generated with `https://` when the app runs behind a reverse proxy such as an AWS ALB or Azure
  Application Gateway that terminates TLS. Without this, the container sees plain HTTP and generates
  `http://` links, which can break downloads due to auth cookies being stripped on redirect.

<!-- CHANGELOG_BOUNDARY -->

# 0.19.2 <small>2026-04-29</small>

## 💅 Improvements
- Move `samples` folder to the same level as `App_Data` so sample files are not nested inside Orchard's managed data directory.

<!-- CHANGELOG_BOUNDARY -->

# 0.19.1 <small>2026-04-28</small>

## 🐛 Bug Fixes
- Remove dependency on location partial so a task using the shared form control doesn't error out when handling hidden fields.

<!-- CHANGELOG_BOUNDARY -->

# 0.19.0 <small>2026-04-26</small>

## 🚀 Features
- Add map picker for forms (`input-type="map"`). Configure latitude and longitude parameters with
  `input-type="map"` to render an interactive MapBox map inline in the form. Users can click or drag
  a pin to set coordinates, which sync to the editable numeric inputs. Typing directly in the inputs
  repositions the pin. Works in standard and modal form modes. See `docs/map-picker.md`.

<!-- CHANGELOG_BOUNDARY -->

# 0.18.2 <small>2026-04-12</small>

## 💅 Improvements
- Updated to Transformalize 1.1.0 to get _bucketize_ transform 🪣👀.

<!-- CHANGELOG_BOUNDARY -->

# 0.18.1 <small>2026-04-08</small>

## 💅 Improvements
- Added [AutoSetup](https://github.com/OrchardCMS/OrchardCore/blob/v2.2.1/src/docs/reference/modules/AutoSetup/README.md) for bypassing setup screen and configuring with environment variables instead (usually passed into container)
- Added _DatabaseShells_ for similar reasons

<!-- CHANGELOG_BOUNDARY -->

# 0.18.1 <small>2026-04-08</small>

## 💅 Improvements
- Remove need for Nito.Async package by switching a whole bunch of methods to async

## 🐞 Bug Fixes
- Fix bool handling in markdown to clipboard feature

<!-- CHANGELOG_BOUNDARY -->

# 0.17.8 <small>2026-04-06</small>

## 🐞 Bug Fixes
- Check for content item permission before adding them to Transformalize types
- Also get back to 0.* versions (accidently went to 1.*)

<!-- CHANGELOG_BOUNDARY -->

# 0.17.7 <small>2026-04-05</small>

## 🐞 Bug Fixes
- Remove chart flash before animation
- Add content item permissions part to Transformalize types

<!-- CHANGELOG_BOUNDARY -->

# 0.17.6 <small>2026-04-05</small>

## 🚀 Features
- Add report title and record count to chart view

## 🐞 Bug Fixes
- Fix chart animations

<!-- CHANGELOG_BOUNDARY -->

# 0.17.5 <small>2026-04-04</small>

## 🚀 Features
- Charts are now interactive; click a slice or bar to filter the report by that value.

## 🐞 Bug Fixes
- Fix single-quoted values appearing doubled in chart labels and legends.

<!-- CHANGELOG_BOUNDARY -->

# 0.17.4 <small>2026-04-04</small>

## 🚀 Features
- Incorporate Vlad's chart feature with modifications.

<!-- CHANGELOG_BOUNDARY -->

# 0.17.3 <small>2026-04-02</small>

## 🐞 Bug Fixes
- Respect report filter when selecting all records and using modal bulk actions
- Don't add dragging to report headers unless edit mode is enabled

<!-- CHANGELOG_BOUNDARY -->

# 0.17.2 <small>2026-03-30</small>

## 🚀 Features
- Add a search button inside the facets multi-select

<!-- CHANGELOG_BOUNDARY -->

# 0.17.2 <small>2026-03-28</small>

## 🛠️ Maintenance
- Update content permissions to 1.1.0
- Override vulnerable HtmlSanitizer package

<!-- CHANGELOG_BOUNDARY -->

# 0.17.0 <small>2026-03-28</small>

## 🚀 Features
- Added Bootswatch Theme
- Added Markdown copy option on report page

<!-- CHANGELOG_BOUNDARY -->

# 0.15.1 <small>2026-03-17</small>

## 🐞 Bug Fixes
- All parameters are displayed on map, calendar pages so you don't lose filters when you press search

## 🛠️ Maintenance
- Update transformalize packages and dependencies

<!-- CHANGELOG_BOUNDARY -->

# 0.15.0 <small>2026-03-07</small>

## 🐞 Bug Fixes
- Replace synchronous `Run` with async methods to prevent deadlocks when a `SynchronizationContext` is present (Azure/IIS)

<!-- CHANGELOG_BOUNDARY -->

# 0.14.0 <small>2026-02-17</small>

## 🚀 Features
- To open bulk actions and forms up in a modal instead of another page, add `modal="true"` to the `action`. See [crime](src/Site/App_Data/samples/sacramento-crime/report.xml) and [gotup](src/Site/App_Data/samples/gotup/got-up-report.xml) for examples.

## 🐞 Bug Fixes
- Disable `invalid-characters` for batch fail tasks (in recipes) in order to see error messages better.
- Load `jquery-ui` in _head_ rather than _foot_ to avoid a flurry of console errors
- Switch from `\` (windows) to `/` (linux) in sample file paths
- Update some `badge-warning` to `text-bg-warning` in some samples (bootstrap css)

<!-- CHANGELOG_BOUNDARY -->
