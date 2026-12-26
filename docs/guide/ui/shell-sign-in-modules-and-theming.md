# UI shell: sign-in, modules, components, theming and publishing

## 5. Sign-in and API calls

**Sign-in is on the server.** In `Oidc` mode it is a cookie plus OpenID Connect (authorization code flow with PKCE and a
refresh token). Tokens stay in the memory of the server, never in the cookie or the browser, so by default one node serves a
user and a restart signs everybody out. [Sharing sign-ins between nodes](#sharing-sign-ins-between-nodes) changes that.

| Address (below the application base) | Does |
|---|---|
| `GET authentication/login?returnUrl=` | starts a sign-in; only a local return address is followed (`LocalReturnUrl`) |
| `GET authentication/logout` | asks the user to confirm signing out (a page of the server half's own, which links the icon of the application) |
| `POST authentication/logout` | signs out here and at the identity provider; needs an anti-forgery token |
| `_api/{name}/...` | the forwarder for the browser's API calls |

A sign-in ends by signing out (also the provider's front-channel sign-out), by the provider ending the grant, by a new
sign-in of the same browser, after `SessionIdleTimeout` without use, or after `SessionMaximumLifetime`, which no activity extends. Then the refresh
token is revoked, forwarded calls that are still open are cut off and the user's circuits turn anonymous. A provider
that still has a session of its own may sign the user in again without asking for the password.

**API calls.** An API is a `UiDownstreamApi`: a name, the base address as the server reaches it, and the scopes or
resource its token needs. Register a client of your own with `AddUiApiClient<T>`; `ReportsClient` here stands for your
own class:

```csharp
builder.Services.AddUiApiClient<ReportsClient>(
	new UiDownstreamApi("reports")
	{
		ServerBaseAddress = new Uri("https://reports.contoso.example"),
		Scopes = ["reports.read"],
	},
	(client, _) => new ReportsClient(client));
```

- The client is scoped and built in the caller's scope, so the credential is that of the current user. The credential
  goes only to addresses below the base address. When the user has to sign in again, the call is not sent, the client
  gets `401`, and the layout shows a sign-in-again bar.
- **Server render mode**: the host calls the API itself, with the user's token.
- **WebAssembly render mode**: register the client in both projects (the browser needs no base address). The browser
  calls `_api/{name}/` of the host with the anti-forgery header `X-UI-CSRF`, and the forwarder adds the user's token.
  Only registered APIs are reached, only below their base address, and only by a signed-in user.
- The forwarder passes on only the request headers an API call needs (what the body is, what the caller can read,
  conditions and caching, `Last-Event-ID`, W3C trace context but not `baggage`); `UiShellServerOptions` lists them. Add
  another to `ForwarderAdditionalRequestHeaders`, also when the header already works in the Server render mode, where no
  call goes through the forwarder. `Cookie`, `Authorization` and the other headers that say who calls can never be
  added.
- Of the API's response headers the browser gets neither cookies and cross-origin policy nor `Location`,
  `Content-Location` and `Refresh`: an address that the API names can be an internal one. The status code is unchanged.
- With **more than one API** in `Oidc` mode, each needs `Scopes` or a `Resource`, or the host does not start, so that no
  API receives a token that another one accepts only because it came from the sign-in.
- In the WebAssembly render mode the host writes who is signed in into the page. Only the user's name and roles reach
  the browser, never a token, and there is no browser-side OpenID Connect client or second client registration at the
  identity provider.

To use other credentials or another sign-in, register your own `IApiCredentialProvider`, `IUiSignInActions` or
`IUiRequestPreferences`.

### Sharing sign-ins between nodes

Without more, nothing is written outside the process: a restart, or a request that reaches another node, finds no sign-in
and the user signs in again. Call `AddUiShellServerDistributedSessions` to keep the sign-ins where a restarted or another
node can read them. It works before or after `AddUiShellServer`:

```csharp
builder.Services.AddStackExchangeRedisCache(options => options.Configuration = "cache:6379");
builder.Services.AddUiShellServerDistributedSessions();
```

- **What the host provides.** An `IDistributedCache` of its own choice (Redis, SQL Server or another). The call does not
  register one, and the host does not start without it. It also shares the data-protection key ring between the nodes
  (`PersistKeysTo...`), because the entries, the sign-in cookie and the anti-forgery token are protected with it. The
  in-process `AddDistributedMemoryCache` shares nothing and loses its entries on a restart, so it starts with one warning.
- **What is stored.** Per sign-in one entry, `goldbull-ui-session:{id}`, holding the tokens, **encrypted** with the
  data-protection key ring under its own purpose, and one unencrypted index entry per session of the identity provider (a
  list of sign-in identifiers and their expiry times under a hash of the issuer and the session id, nothing secret), which
  lets a front-channel sign-out find the sign-ins of that session on any node. The index entry expires with the longest of
  those sign-ins.
- **How long.** An entry expires at the earlier of the idle timeout (plus one revalidation interval, because a use is
  written at most once per interval) and the maximum lifetime of the sign-in, so the cache forgets it on its own. Every node
  still enforces the exact timeouts.
- **When it is written.** On sign-in, on a token refresh, and on use, at most once per `SessionRevalidationInterval`. Every
  interval a live sign-in is compared with the cache: one that another node ended ends here too, with its `Ended` token
  cancelled and no second revocation of the refresh token.
- **When the cache fails.** A failure is logged and never signs a user out of a healthy node, which goes on from its own
  memory. A lost cache means the users sign in again. An entry that cannot be read, because the key ring changed, is logged and
  treated as not found.
- **When a front-channel sign-out cannot finish.** If the store cannot be searched (its index of the provider session cannot be read, for example), or a sign-in cannot be removed from it,
  `/signout-oidc` answers with status 503 and not with success. The sign-ins of this node have ended all the same.
- **Your own store.** Implement `IUiSessionPersistence` (`SaveAsync`, `LoadAsync`, `RemoveAsync` and
  `FindByProviderSessionAsync`; it honours `ExpiresAt`, is safe for concurrent nodes and encrypts what it keeps) and register it
  before or after the call: a persistence that is already registered wins. The contract suite
  `UiSessionPersistenceContractTests` in the repository tests an implementation.

Limits:

- ⚠️ Two nodes can refresh one sign-in at the same moment, because each holds its own refresh lock. An identity provider
  that rotates refresh tokens and treats a second use as theft may then end the grant. Session affinity at the load balancer
  avoids it.
- ⚠️ The index of a provider session is read, changed and written back without a lock, so two sign-ins of one provider
  session created at the same instant can lose one identifier. That sign-in is then not ended by a front-channel sign-out and ends
  by its own timeout.
- ⚠️ A sign-in that ends cuts the open streams of the node that holds them at once; the streams of other nodes close at their
  next revalidation, up to one interval later.
- Each request can cost a cache call, kept down by the write throttle.

## 6. Modules, navigation and permissions

```csharp
builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly)
{
	NavGroups = [new("contoso", "Contoso")],
	NavItems = [new("Reports", "reports") { GroupId = "contoso", RequiredPermission = "reports.read" }],
	Commands = [new("Open this week's report", "reports?week=current") { Category = "Contoso" }],
	StyleSheets = ["contoso.css"],
});
```

- `UiModule` ids are unique. Navigation groups with the same id are one group, also across modules; entries are ordered
  by group order, then `Order`, then title. `MatchExact` marks an entry current only at its own address.
- An entry with `RequiredPermission` is shown only when the `IUiPermissionProvider` of its module grants it. Without a
  provider, while it is asked and after a failed lookup it stays hidden. **This hides links only**: the page and the API
  check the permission themselves.
- `PermissionView` (`ModuleId`, `Permission`) does the same for markup.
- The `Icon` of a `UiNavItem`, a `UiCommand` or a `UrlTab` is a key of `UiIcons` (such as `UiIcons.DASHBOARD`) or one
  `svg` element of your own; any other text draws nothing. **SVG markup is written into the page unescaped**, scripts and
  event handlers included: write it in the module's code, never take it from a user or a server.
- A provider can derive from `CachedUiPermissionProvider`, which loads a user's permissions once, asks again when the
  authentication state changes or `Invalidate` is called, and does not keep a failed lookup. A lookup that takes longer
  than `LookupTimeout` (a protected virtual property, ten seconds by default) fails with a `TimeoutException` and its
  token is cancelled, so that a backend that never answers does not hold up a server-rendered page:

```csharp
using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

internal sealed class ContosoPermissions(AuthenticationStateProvider state) : CachedUiPermissionProvider(state)
{
	public override string ModuleId => "contoso";

	protected override Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
		=> Task.FromResult<IReadOnlySet<string>>(
			user.IsInRole("reports") ? new HashSet<string> { "reports.read" } : new HashSet<string>());
}

// in Program.cs, in the browser project too
builder.Services.AddScoped<IUiPermissionProvider, ContosoPermissions>();
```

**Header items.** A module puts a component of its own into the top bar with `UiModule.HeaderItems`, for example a choice
of what the module's pages are about. The shell renders the items of every module before its own controls, ordered by
`Order` and then by the order the modules were registered in; a shell without a top bar ignores them. The component is
created without parameters, so it takes what it needs from dependency injection. A header item shows only on an
interactive page, so not on the pages that only report a failed address or request. `AddUiModule` throws an
`ArgumentException` for an item whose type is not a concrete component (it must implement `IComponent` and be neither
abstract, an interface nor an open generic type), so that a mistake stops the host at start:

```csharp
new UiModule("contoso", typeof(Program).Assembly)
{
	HeaderItems = [new UiHeaderItem(typeof(ContosoRegionChoice), order: 10)],
};
```

**Addresses that depend on the tab.** A module whose pages are about something the user chose, such as the workflow
module's task hub, registers a scoped `IUiNavLinkResolver` with the `UiModule.Id` it serves. The menu asks it for the
address of each entry of that module and renders the result as the `href`, so that a modified click or a new tab opens it;
the palette asks it when a command of the module is chosen. `Resolve` receives the address the module declared, relative
to the application base, and returns the one to render, or the same address when nothing applies. It does no I/O. A
component that follows the resolver listens to its `Changed` event, which can come on any thread, and stops listening when
it is disposed. An entry of a module without a resolver keeps its address.

**Command palette.** A button in the top bar, Ctrl+K or Command+K opens it; the shortcut does nothing while a modal
dialog is open. It lists the navigation entries and the
`Commands` of every module, asks the module's permission provider at each opening, and leaves out what is not granted
or cannot be asked (a `UiCommand` needs all of its `RequiredPermissions`). Arrow keys choose, Enter runs, Escape closes
and returns the focus. A shell of your own may ignore the commands.

**Narrow screens.** Below 768 px the shell takes its phone layout: the navigation is a drawer over the page, opened with
the button of the top bar. Opening it moves the focus into the drawer, and Tab and Shift+Tab stay there while it covers
the page. Escape closes it and returns the focus to the button; a click beside it or choosing a page closes it too. These
keys are left alone while the focus is inside a dialog, menu or list, and while a modal dialog is open.

## 7. Component kit

`Ui` (namespace `GoldBull.Ui.Components`) holds components that any shell can theme:

| Need | Components |
|---|---|
| Page frame and states | `PageHeader`, `StateView` (loading, empty, error with retry, sign-in required, forbidden, not found, feature off), `UiErrorBoundary`, `UiSignInRequiredNotice`, `SignInAgainNotice`, `SignInAgainButton` |
| Lists | `RecordTable`, `FilterBar`, `UrlTabs`, `StatTile`, `StatusChip`, `KeyValueGrid`, `GanttTimeline` |
| JSON and forms | `JsonViewer` (tree, table, schema), `JsonTree`, `JsonEditor`, `SchemaForm` |
| Time and text | `BrowserTimeZone`, `LocalTime`, `RelativeTime`, `MonoText`, `CopyButton`, `SecretReveal` |
| Behaviour | `ConfirmDialog`, `PermissionView` |
| Icons | `UiIcons`, `UiItemIcon` |

`BrowserTimeZone` goes around the layout, `OverlayProvider` and `ToastProvider` included, so that times show in the user's
zone; the shell's layout has it.

**Vocabulary.** A component that takes a colour takes a `UiTone` (`Default`, `Primary`, `Secondary`, `Info`, `Success`,
`Warning`, `Error`), never a colour: `StatTile.Tone`, `StatusChip.Tone`, `GanttItem.Tone` and
`ConfirmDialog.ConfirmTone`. `CopyButton.Size` is a `UiSize` (`Small`, `Medium`). `UiIcons` is the one icon table of the
kit and the screens: an icon is named by a key of it, and `UiIcons.Find` gives the glyph for Lumeo's `Icon`. The glyphs
are compiled into the assembly, so nothing is fetched for an icon.

**JSON editor.** `JsonEditor` wraps Lumeo's code editor (CodeMirror). It has a `Label`, says on which line and position
the text stops being JSON, reports `ValidityChanged`, honours `Required`, `ReadOnly` and `Disabled`, and has a Format
button. Until the editor runs, a read-only text area shows the text; if its scripts cannot be loaded, the component says
so and the text can be read but not changed. `SchemaForm` uses it for what it cannot draw as fields.

**Records.** `RecordTable` is built on Lumeo's table parts, with sorting, selection with a bar for bulk actions and "load
more". On a screen narrower than 600 px the same rows show as cards, each value labelled with its column.

**Dialogs and messages** go through Lumeo's services, which show them in the `OverlayProvider` and `ToastProvider` of the
layout:

```razor
@inject IOverlayService Overlays
@inject IToastService Toasts

@code {
	private async Task DeleteAsync()
	{
		(bool confirmed, string reason) = await ConfirmDialog.AskAsync(
			Overlays, "Delete report", "The report is removed for everybody.", "Delete", UiTone.Error);

		if (confirmed)
		{
			// delete the report, with the reason when the dialog asked for one
			Toasts.Success("The report was deleted.");
		}
	}
}
```

`showReasonField` asks for an optional reason, and `requiredText` makes the user type a name before the confirm button
works. Cancel, Escape and leaving the page all answer "not confirmed".

`SchemaForm`, `JsonTree`, `JsonViewer`, `GanttTimeline`, `CopyButton`, `SecretReveal`, `UrlTabs`, `FilterBar` and the
time and permission components have no counterpart in Lumeo: they are components of the kit, built from Lumeo's parts and
from plain markup.

### User preferences

A component keeps what a user chose, such as a saved filter or whether a list refreshes itself, in an
`IUiPreferenceStore`. The store is a scoped service of one user. `AddUiShell`, `AddUiModule` and `AddUiBrowserSignIn`
register the default (`AddUiPreferences` does it alone).

A preference is a `UiPreferenceKey<T>`: a namespace, a name (lower-case letters, digits and single hyphens, at most 64
characters each), the source-generated JSON metadata of the value and whether the server needs to see it. The store has
`GetAsync`, `SetAsync`, `RemoveAsync` and a `Changed` event, which names the key and says whether the change was made
elsewhere, such as in another tab.

```csharp
using System.Text.Json.Serialization;

internal sealed record ReportView(string Period, bool ShowArchived);

[JsonSerializable(typeof(ReportView))]
internal sealed partial class ReportJsonContext : JsonSerializerContext;

internal static class ReportPreferences
{
	public static UiPreferenceKey<ReportView> View { get; } =
		new("contoso", "report-view", ReportJsonContext.Default.ReportView);
}
```

```razor
@inject IUiPreferenceStore Preferences

@code {
	private ReportView _view = new("week", ShowArchived: false);

	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		// After the first interactive render: only then is there a browser to ask.
		if (firstRender && await Preferences.GetAsync(ReportPreferences.View) is { } stored)
		{
			_view = stored;
			StateHasChanged();
		}
	}

	private ValueTask ShowArchivedAsync(bool show)
	{
		_view = _view with { ShowArchived = show };
		return Preferences.SetAsync(ReportPreferences.View, _view);
	}
}
```

**The default store** keeps each value as JSON in the browser's local storage under `ui.pref.{namespace}.{name}`.

- A **server-visible** key is also kept in the cookie of that name, so that the next request carries it and a page
  rendered on the server can use it. Its value is limited to `IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH` (3072
  characters once percent-encoded); `SetAsync` throws an `ArgumentException` for a longer one. A server reads it from the
  request with `IUiRequestPreferences.GetPreference(key)`.
- While a page is only rendered ahead there is no browser: a read is answered from what the scope holds, then, for a
  server-visible key, from the request, and a write stays in that scope and is not persisted. Write after the first
  interactive render.
- A browser that blocks or has filled local storage raises no error: the value lasts for the circuit or the tab. A caller
  that has to know asks the store whether it implements `IUiPreferencePersistence`, as the default one does.
  `IsAvailableAsync` answers `false` only when the browser says that its storage is blocked; where it cannot be asked, it
  answers `true`. `TrySetAsync` answers `false` when the value was not kept.

**Stored values are input from outside the application**: a user or a script can change them. A value that cannot be read
as the type of its key counts as not there, but one that can be read may still be anything of that type. Check it against
what the application allows before it decides something or is rendered.

**Your own store**, for example in a database, implements `IUiPreferenceStore` and is registered as a scoped service.
The shell's appearance menu logs a failure of the store and keeps the page as it is; other components do not all catch
one, so a store handles what it can itself. A store that can fail to keep a value without throwing implements
`IUiPreferencePersistence` as well, so that the workflow screens can tell the user.
Register it with `Add...` before or after the calls above: they add the default only when no store is there, and a store
added later wins.

```csharp
builder.Services.AddScoped<IUiPreferenceStore, DatabasePreferenceStore>();   // your class
```

The workflow screens keep their saved filters, the live-update choice and the list order in the store
([workflow screens](workflow-screens.md#saved-filters)).

## 8. A custom host

A module does not need the shell. `samples/Ui/CustomHost` hosts the workflow screens with its own document, router,
layout and colour scheme, using `Ui.Shell.Server` for sign-in only:

```csharp
builder.Services.AddLumeo();
builder.AddUiShellServer("Authentication");
builder.Services.AddWorkflowUi(builder.Configuration);

WebApplication app = builder.Build();

app.Services.VerifyUiHost(typeof(Program).Assembly);
app.MapUiShellServer<HostDocument>();   // the host's own root component
```

What the host supplies by hand:

| Part | In the sample |
|---|---|
| Document with `<base href>`, an icon link (`data:,` in the sample, an empty icon, so that the browser does not ask for `/favicon.ico`), `HeadOutlet`, the style sheets `_content/Lumeo/css/lumeo.css`, `_content/Lumeo/css/lumeo-utilities.css`, `_content/GoldBull.Ui/ui.css` and every `UiModule.StyleSheets` entry, the `window.lumeoCdn` script that points Lumeo at the [local scripts](#third-party-scripts), the Blazor script, and `data-enhance-nav="false"` on the body ([§9](#9-theming)) | `HostDocument.razor` |
| Router with the module assemblies (`UiModuleAssemblies.GetAdditional`) and `AuthorizeRouteView` | `HostRoutes.razor` |
| Layout with `OverlayProvider` and `ToastProvider`, and optionally `BrowserTimeZone` (around the providers too, for the times in dialogs), `UiSignInRequiredNotice` and `UiErrorBoundary` | `Layout/HostLayout.razor` |
| Pages at `/error` and `/not-found`, where `MapUiShellServer` executes failed and unknown requests again | `Pages/` |
| Colour scheme and `--ui-*` values | `wwwroot/host.css`, and `data-theme="northwind"` on `<html>` |

The sample puts the `WorkflowHubSwitcher` in its own layout, and a switch opens the matching page of the chosen hub. Its
header links (Dashboard, Instances, Start, Entities) are built once from `WorkflowUi:DefaultTaskHub`, so after a switch they
still lead to the configured default hub, not the selected one. That is a limit of the sample: the shell's menu follows the
hub through an `IUiNavLinkResolver`, which a host with its own layout has to use itself. The switcher needs the scope
`workflow.hubs.list` ([Listing task hubs](workflow-screens-detail-page-and-run-graph.md#9-authentication)).

The sample has one look and no switch, so it does not load Lumeo's theme script (`_content/Lumeo/js/theme.js`), which
keeps a user's choice; the message of `VerifyUiHost` lists that script among what it cannot check.

A custom host defines a colour scheme in CSS: rules for `[data-theme="name"]` that set Lumeo's `--color-*` variables and
`--radius`, and the custom properties of the
[theming contract](design-tokens.md#6-theming-contract-of-the-component-kit). Every property has a fallback, so a host
sets only what it wants. It loads `ui.css`, not `shell.css`: the component kit does not know the shell. A host with a
scheme of its own checks the contrast of its pairs, as [§7.2 of the tokens](design-tokens.md#72-contrast) lists them for
the shell's; the sample's `HostThemeTests` computes white text on each role colour, at rest and hovered.

Without `Ui.Shell.Server`, the host also supplies authentication, authorization, the cascading authentication state, an
`IApiCredentialProvider` and the mapping of the module assemblies and static assets. `VerifyUiHost` throws when a needed
service is missing or two pages answer one route (the custom host sample passes its own assembly, so that its pages are
compared with the modules'), and lists what it cannot check; the router, layout and document are among those. The README of
`Workflow.Ui` (`../src/workflow/Ui/README.md`), shipped in its package, is the checklist.

A host with another component library is not covered: the modules are written on Lumeo.

## 9. Theming

Components and module screens carry no theme: they follow the
[theming contract](design-tokens.md#6-theming-contract-of-the-component-kit), which is Lumeo's variables plus a few
optional `--ui-*` custom properties with fallbacks. `Ui.Shell` styles them with its
[`goldbull` colour scheme](design-tokens.md#7-default-theme-of-the-shell) and lets each user change the look.

### The appearance menu

The button in the top bar opens a panel with a drop-down for each choice. A choice applies at once.

| Choice | Offered by default | Default |
|---|---|---|
| Mode (`Modes`) | System, Light, Dark | System |
| Colour scheme (`Schemes`) | `goldbull`, and Lumeo's `zinc`, `blue`, `green`, `rose`, `orange`, `violet`, `amber`, `teal` | `goldbull` |
| Style (`Styles`) | `default`, `new-york` | `default` |
| Base colour (`BaseColors`) | `slate`, `gray`, `zinc`, `neutral`, `stone` | `slate` |
| Radius (`Radii`), in rem | 0, 0.3, 0.5, 0.75, 1 | 0.5 |

- The base colour shows with the `goldbull` and `zinc` schemes. The other schemes of Lumeo bring neutrals of their own.
- The two styles look the same in the Lumeo version used here: `new-york` changes only the default radius, which the
  chosen radius overrides. `options.Appearance.Styles = ["default"]` takes the drop-down away.

A host restricts a choice or changes what applies without one:

```csharp
builder.Services.AddUiShell(options =>
{
	options.Appearance.Schemes = ["goldbull", "blue"];
	options.Appearance.Styles = ["default"];        // one entry: no drop-down
	options.Appearance.Default = options.Appearance.Default with { Mode = ShellColorMode.Dark };
});
```

Set the same in the browser project. A choice with one entry has no drop-down, and with nothing to choose there is no
button. `Default` has to be among what is offered, so a host that removes a default value names another; an empty list or
a default outside its list throws an `InvalidOperationException` when the options are first used. A stored value that the
host does not offer is ignored and the default applies in its place.

**A scheme of your own** is a style sheet with `[data-theme="name"]` and `[data-theme="name"].dark` rules that set
Lumeo's variables and, if you want them, the `--ui-*` properties. A module lists it in its `StyleSheets` and its name goes
into `Schemes`. `shell.css` and the rest of the shell take their colours from those variables.

**Where the choice is kept.** The appearance is the server-visible preference `shell.appearance`
([user preferences](#user-preferences)): local storage and the cookie `ui.pref.shell.appearance`. The server reads the
cookie and writes the appearance into the page it sends (the `dark` class, `data-theme`, `data-base-color` and
`--radius` on `<html>`), so a reload shows no change. What the operating system prefers is not known to the server: in
System mode a script in the head applies it before the page shows. Once the page is interactive, what the preferences
store holds applies. A browser that still has only the colour-mode cookie of an earlier version keeps that mode.

The not-found and error pages are rendered without a circuit, so they show the top bar without the navigation, the command
palette and the appearance menu: nothing in them could act there. The account menu would not open either, so for a
signed-in user the bar shows the name and a Sign out link, which leads to the page that asks to confirm and posts the
anti-forgery token; with a circuit the menu stays.

### Third-party scripts

The code editor (CodeMirror 6) and the charts (Apache ECharts) come from copies inside the `GoldBull.Ui` package, served
below `_content/GoldBull.Ui/vendor/`. No script or style is loaded from a CDN and the shell has no option to do so; the
only thing it can take from outside is a [font](#10-fonts), and only when you switch that on.

- The versions and licences are pinned in
  `src/foundation/Ui/wwwroot/vendor/VENDORED_VERSIONS`,
  and
  `scripts/pwsh/Sync-UiVendorAssets.ps1`
  regenerates the folder. The licence texts are packed with the files.
- `ShellDocument` sets `window.lumeoCdn` (`codeMirrorBase`, `echarts`) to the copies before any script of Lumeo runs, so
  Lumeo's own editor and chart components in your pages use them too. A document of your own sets the same.
- A `JsonEditor` of your own pages can take CodeMirror from elsewhere with its `EsmBase` parameter, a folder that serves
  the modules under the same names. The editors inside `SchemaForm` and the workflow screens, and the charts of the
  workflow dashboard, always use the packaged copies. A `Content-Security-Policy` then has to allow the other origin
  under `script-src`.
- The kit also ships a Blazor JavaScript initializer, `GoldBull.Ui.lib.module.js`, which every application that
  references the package loads from its own origin. It lets Enter and the space bar open and choose in a drop-down.

**Content-Security-Policy.** `ShellDocument` has two executed inline scripts (`window.lumeoCdn`, and one that hands the
rendered appearance to Lumeo's theme script), a `style` attribute on `<html>`, and Lumeo's components set styles on
elements. The shell host sends a policy that allows exactly that: a new nonce for each request, put on the two inline
scripts, `style-src-attr` for the style attributes, and in the WebAssembly mode `wasm-unsafe-eval`. The policy as a list of
directives with the reason of each, the other security headers and the opt-out are in
[`UiSecurityHeadersOptions`](shell.md#uisecurityheadersoptions). The nonce also reaches the code editor, through
`window.lumeoCdn.cspNonce`, for its style element.

### Your own document

A host that needs more in the document writes its own root component around `ShellFonts` and `ShellRoutes`;
`ShellDocument` is the one the shell provides.

A document of your own must read `IUiRequestNonce` and put the nonce on each of its inline scripts, and, when it hosts the
code editor, set `window.lumeoCdn.cspNonce` to it. Otherwise switch the policy off (`Ui:SecurityHeaders:Enabled`) or replace it
with one of your own that names its own sources. A proxy or host that already sends one of these headers keeps its own
value: the middleware never overwrites. A proxy that terminates TLS must pass the forwarded scheme, or no
`Strict-Transport-Security` is sent ([behind a reverse proxy](shell.md#behind-a-reverse-proxy)).

A document with server rendering has `data-enhance-nav="false"` on its `<body>`, as `ShellDocument` does. A circuit is told
the address of the page it starts on, and only that. A link followed before the circuit has taken the page over is an
enhanced navigation by default: the browser changes the address and patches the next page in, and the circuit then
renders the page of the address it was told, so that the address names one page and the screen shows another until the
user navigates again. With the attribute that link loads the next page anew, and once the circuit routes it follows links
itself. WebAssembly reads the address of the browser when it starts, so `ShellDocument` leaves the attribute out there.

## 10. Fonts

By default a browser loads the two families of the default colour scheme from the copies in the `Ui.Shell` package, and no page
contacts a font service. A host can switch Google Fonts on (`UiShellOptions.UseFontCdn = true`, or the configuration
value `Ui:UseFontCdn` set to `true`), with the package copies as the fallback; then **every user's browser contacts
Google**. The order of the fallback, the privacy and Content-Security-Policy consequences and a document of your own are
in [where the fonts come from](design-tokens.md#74-where-the-fonts-come-from).

## 11. Publishing the packages

The packages are `GoldBull.Ui.Abstractions`, `GoldBull.Ui`, `GoldBull.Ui.Shell`, `GoldBull.Ui.Shell.Server`,
`GoldBull.Workflow.Api.Client`, `GoldBull.Workflow.Ui` and `GoldBull.Workflow.Ui.Approvals`. A GitHub release publishes
them to nuget.org and GitHub Packages ([getting started](../getting-started.md#getting-the-packages)); take them all at
the same version.

To use packages you built yourself, pack the solution filter and push them, with the other `GoldBull.*` packages they
depend on, to your own feed:

```bash
dotnet pack dotnet-projects.linux.slnf -c Release -o artifacts/nupkg
```

Packing `Ui.Shell` needs `pwsh` on the
`PATH` (build commands, `docs/dev/development-process.md`).

**Static web assets** travel inside the packages and are served below `_content/<package id>/`:

| Package | Assets |
|---|---|
| `GoldBull.Ui` | `ui.css`, `ui.js`, `GoldBull.Ui.lib.module.js`, CodeMirror and ECharts with their licences below `vendor/` |
| `GoldBull.Ui.Shell` | `goldbull-scheme.css`, `shell.css`, `shell.js`, `shell.appearance.js`, `favicon.svg`, `fonts.css`, `fonts.js`, the font files below `fonts/` with each family's `OFL.txt` |
| `GoldBull.Workflow.Ui` | `workflow-ui.css` and the scripts of its components |

- A host serves them with `MapStaticAssets`, which `MapUiShellServer` calls, and `dotnet publish` of the host carries
  them along. Nothing is copied into the host's source.
- Each of these libraries has a `build/Project.props` that is packed in place of the SDK's generated props and imports
  the static web asset lists itself. A new Razor class library has to do the same, or its consumers get no assets
  (`docs/dev/architecture.md#rule-3-global-usings-for-public-folders`).
- The packed props of `Ui` add the global usings `Lumeo` and `Lumeo.Services` to a consumer, those of `Ui.Shell` add
  `Lumeo`. `Lumeo` and its dependencies arrive transitively.
- The `Ui.Shell` package also carries the font notice, `THIRD-PARTY-NOTICES.Fonts.md`.

## 12. Samples and tests

Contributor material, moved to `docs/dev/ui/shell.md`.

## 13. Related docs

- [Workflow UI](workflow-screens.md): the workflow screens.
- [WebAssembly render mode](webassembly.md): what differs in the WebAssembly render mode.
- [Design tokens](design-tokens.md): the theming contract and the default colour scheme.
- `docs/dev/architecture.md#blazor-ui-layering`: layering rules of these projects.
