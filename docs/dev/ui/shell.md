# UI shell — contributor notes

## Rules for UI components

The kit (`Ui`), the shell, `Workflow.Ui` and `Workflow.Ui.Approvals` are built on Lumeo. What a contributor holds to:

- **No utility class of Tailwind or Lumeo in our markup.** Only Lumeo's precompiled style sheets are served and no
  Tailwind build runs, so a utility class that Lumeo's own components do not use does not exist. Our classes
  (`ui-*`, `ui-shell-*`, `wf-*`) are styled in our style sheets. A convention: no test enforces it.
- **Colours and fonts** come from Lumeo's variables and the `--ui-*` properties of the
  [theming contract](../../guide/ui/design-tokens.md#6-theming-contract-of-the-component-kit)
  (`UiThemingRuleTests`).
- **Vocabulary.** A parameter that means a colour is a `UiTone`, a size a `UiSize`, an icon a key of `UiIcons`. Only the
  icon table names the icon pack. A convention: no test enforces it.
- **Dialogs** are Lumeo overlay bodies opened through `IOverlayService` (cancelling themselves on navigation), messages go
  through `IToastService`. A convention: no test enforces it.
- **Lumeo's `Button` runs `OnClick` while `Disabled`** under bUnit, and a second press can be in flight in a browser, so a
  handler that must not run twice returns early itself. A convention: no general test enforces it.
- **No script call before the first interactive render**, and components import their modules then. A convention: no
  general test enforces it.
- **Test hooks** are `data-testid` attributes and roles, not class names of the library. A convention: no test enforces
  it.
- **bUnit** contexts register `Services.AddLumeo()` with loose script interop (`KitTestContext` and the contexts of the
  shell and the screens); `AddLumeoForTests` of the kit's tests also renders the overlay and toast providers, which closes
  the service collection. A test project copies the few lines it needs: it links no source file of another.
- **Layering** (`UiLayeringRuleTests`): `Ui.Abstractions` takes no project, package or framework reference; `Ui`,
  `Ui.Abstractions`, `Workflow.Ui` and `Workflow.Ui.Approvals` never reach `Ui.Shell`; only `Ui.Shell.Server` takes the
  ASP.NET Core shared framework. `UiLibraryRuleTests` keeps the library used before Lumeo out of `build/`, `samples/`,
  `src/`, `test/` and the package versions.
- **A new public folder** needs its `<Using>` in the project's `build/Project.props`.

## Header items and link resolvers

- **`UiHeaderItem` is a plain record over `Type`.** `Ui.Abstractions` takes no framework reference, and a component type is
  one of `Microsoft.AspNetCore.Components`, so the contract holds the `Type` and `AddUiModule` checks that it is a concrete
  component. The shell creates it through the render tree builder, not a `DynamicComponent`, so that the trimmer keeps the
  type by its annotation.
- **Header items need an interactive page.** `ShellLayout` renders them with the palette and the appearance menu, which are
  left out of the statically rendered pages (`WithoutCircuit`). A header item that must be there on those pages does not fit.
- **A link resolver is applied at render.** `ShellNavMenu` and `ShellCommandPalette` call `IUiNavLinkResolver.Resolve` when
  they render and when a command is chosen, never when the module is registered, because the answer belongs to the tab. A
  resolver is scoped, rewrites the addresses of its own module only, does no I/O and raises `Changed` when its answers may
  differ; the menu and the palette follow that event and unsubscribe on disposal.
- **`UiUnauthorizedView` words.** The view renders the page's one `h1`, the forbidden state, the links the caller passes and
  the way to another account, and knows nothing of what is denied: the caller passes `Title` and `Message`. `ShellAccessDenied`
  says "Access denied" and "You do not have permission to open this page."; the workflow module's own pages and words are in
  [the workflow hub gate](workflow-screens.md#the-hub-gate).

- **The drawer holds the keyboard only while it covers the page.** `ShellLayout` asks `holdDrawer` in `shell.js` for that
  when the screen is narrow and the navigation is open, and releases it otherwise. Lumeo's mobile sheet handles neither
  Escape nor focus. The script leaves a key alone when it comes from inside a dialog, menu or list, or while a modal
  dialog is open.

## Preferences

The contract is `IUiPreferenceStore` and `UiPreferenceKey<T>` in `Ui.Abstractions`; the browser store is
`UiBrowserPreferenceStore` in `Ui`, registered with `TryAdd` so that a host's store wins in either order
(`UiPreferencesRegistrationTests`). `IUiPreferencePersistence` is an optional facet for a refused write: the browser
store implements it, `IUiPreferenceStore` has no member for it, and a caller tests the store it was given for it. The
keys in use:

| Key | Server-visible | Owner |
|---|---|---|
| `shell.appearance` | yes | the shell; `shell.appearance.js` writes the same local-storage name and cookie |
| `workflow.instance-order` | yes | the instance list |
| `workflow.live-choice` | no | the live service |
| `workflow.filters-<hash>` | no | saved filters, one per user, list and task hub |

A server-visible value is untrusted input that ends up in a page: check it against what is allowed, as
`ShellAppearance.Sanitize` does, and never render the string that was sent.

## Third-party scripts

CodeMirror and ECharts are committed below `src/foundation/Ui/wwwroot/vendor/` and regenerated by
`scripts/pwsh/Sync-UiVendorAssets.ps1`, which pins every package by version and integrity hash and writes
`VENDORED_VERSIONS`. `VendoredAssetsTests` compares the folder with that file; `THIRD-PARTY-NOTICES.md` carries the
licences and `package-content.json` names every packed file. The CodeMirror modules have no extension, so `Ui.csproj`
maps their content type. Change a version in the script, never in the folder.

## Security headers

The pieces: `IUiRequestNonce` is in `Ui.Abstractions`, so that `ShellDocument` (in `Ui.Shell`, which runs in the browser too)
can read the nonce without a notion of a response. `UiRequestNonce`, `UiSecurityHeadersMiddleware`,
`UiSecurityHeadersOptions` and its validator are in `Ui.Shell.Server`, and `MapUiShellServer` puts the middleware first. The
settings are not in `UiShellOptions` for the same reason. The default policy is a constant with the reason of each
addition in its XML docs; the style hash belongs to the vendored component kit and changes with it, and the vendored CodeMirror
carries one marked line that reads the nonce (see `THIRD-PARTY-NOTICES.md`). How to configure it is in the
[guide](../../guide/ui/shell.md#uisecurityheadersoptions).

## Sign-in persistence

`UiUserSessionStore` stays the cache of the live sign-ins of its node, and `IUiSessionPersistence` (in
`Ui.Shell.Server`, with `DistributedCacheUiSessionPersistence` as the one implementation) is only where a sign-in is kept
besides it. What stays in process, on purpose: the live `UiUserSession` with its refresh lock and its `Ended` token, the
timers, and the cancellation of open streams, because none of them can cross a process. The seam holds what must survive:
the snapshot, and an index of the sign-ins of a provider session, since a cache has no scan. Nodes are compared at most once
per revalidation interval, which is why every limit in the guide is bounded by that interval. A new implementation runs
the contract suite `UiSessionPersistenceContractTests`. The guide is
[here](../../guide/ui/shell-sign-in-modules-and-theming.md#sharing-sign-ins-between-nodes).

## Behind a reverse proxy

How the host does it; how to configure it is in the [guide](../../guide/ui/shell.md#behind-a-reverse-proxy).

- **Start-up filter.** `AddUiShellServer` registers `UiProxyStartupFilter`, so the forwarded headers run before everything
  a `Program.cs` adds, the HTTPS redirection and routing included; `MapUiShellServer` would be too late. The filter applies
  the framework's forwarded-headers middleware only when a sender is trusted (with both of its lists empty the framework
  trusts every sender, so `UiProxyOptions` never builds settings that way), then the configured prefix.
- **The prefix feature.** The framework's middleware replaces the path base with `X-Forwarded-Prefix` and removes the
  header, so the filter records what the headers added (`UiForwardedPrefix`). The API forwarder needs it: behind a stripping
  proxy the raw request target lacks that part of the path base, and the forwarder accepts a target with the whole path base
  or with the path base less the recorded part, and refuses any other with `400 Bad Request`.
- **What the design guards against.** A forwarder that expects the whole path base in the raw target answers `400` behind a
  stripping proxy. `UsePathBase` after the header doubles the prefix of a proxy that keeps it and sends it too, so
  `UiProxyPathBaseMiddleware` strips the configured prefix once. A sign-in return address that only has to be local can
  leave the path base, so it has to stay below it and hold no dot segment.
- **Tests on Kestrel.** `TestServer` has no raw request target, so a test of the forwarder or of the raw route values passes
  there and fails behind a real proxy. The proxy tests run the host on Kestrel behind `FrontProxy` (YARP, in
  `test/foundation/Ui/TestIdentityProvider`), which keeps or strips the prefix and replaces the forwarded headers a client
  sends. `PrefixProxyRig` in `test/foundation/Ui/Shell/Server` puts the pieces together; `Apps.Workflow.Server.Tests` and
  the two Selenium projects run the apps behind the same proxy.

## 12. Samples and tests

`VerifyUiHost` also compares the routes of the registered modules' pages and, when a host passes its assembly
(`VerifyUiHost(typeof(Program).Assembly)`, as the custom host sample does), of the host's own, and names two pages that
answer one route ([how](workflow-screens.md#routes-are-built-when-the-application-starts)).

| Sample | Shows | Address |
|---|---|---|
| `samples/Ui/ShellApp` with `ShellApp.Client` | a new application on the shell: a page of its own, the workflow screens and the approval inbox, in both render modes | `https://localhost:52890` |
| `samples/Ui/CustomHost` | a host without the shell, Server render mode | `https://localhost:52892` |

```bash
dotnet run --project samples/Ui/ShellApp --launch-profile "Ui.ShellApp (Server)"
dotnet run --project samples/Ui/ShellApp --launch-profile "Ui.ShellApp (WebAssembly)"
dotnet run --project samples/Ui/CustomHost
```

These profiles run in `Development` mode. The workflow pages of both samples need the workflow API at
`WorkflowApi:BaseAddress` (`https://localhost:5443`), which has to accept calls without a credential. To try the shell
and its appearance menu without an API, open `/reports` of the shell sample; the navigation then says that it could not
load the menu. The "approvals demo" profile signs in for
real: see [Try it with the samples](workflow-screens.md#try-it-with-the-samples).

Tests: `test/foundation/Ui/` (kit, clients, browser sign-in, contracts, preferences, shell and, with an in-process
identity provider, sign-in and forwarder), the browser suites `test/samples/Ui/ShellApp` and
`test/samples/Ui/CustomHost`, and the rules `UiLayeringRuleTests`, `UiThemingRuleTests` and `UiLibraryRuleTests` in
`test/architecture`. `ShellThemeTests` reads the token table of
[the color tokens](../../guide/ui/design-tokens.md#71-color-tokens).

The browser suites need Chrome; the approval demo of the shell sample also needs a container engine
(`Category=Docker`). Run them one project at a time. A skipped browser or container test is not a pass.
