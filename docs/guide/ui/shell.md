# UI shell

> **Scope**: building a Blazor application on the shared UI shell (`Ui.Shell` and `Ui.Shell.Server`), hosting UI
> modules in a host of your own, user preferences, theming, fonts, and publishing the packages. The workflow screens themselves are in
> [`workflow-screens.md`](workflow-screens.md); the dependency rules these projects follow are in
> [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#blazor-ui-layering).

## Table of Contents
1. [Projects](#1-projects)
2. [Getting started in a new project](#2-getting-started-in-a-new-project)
3. [WebAssembly render mode](#3-webassembly-render-mode)
4. [Settings](#4-settings)
5. [Sign-in and API calls](#5-sign-in-and-api-calls)
6. [Modules, navigation and permissions](#6-modules-navigation-and-permissions)
7. [Component kit](#7-component-kit)
8. [A custom host](#8-a-custom-host)
9. [Theming](#9-theming)
10. [Fonts](#10-fonts)
11. [Publishing the packages](#11-publishing-the-packages)
12. [Samples and tests](#12-samples-and-tests)
13. [Related docs](#13-related-docs)

---

## 1. Projects

The components are built on [Lumeo](https://github.com/Brain2k-0005/Lumeo) (MIT) and its code editor and chart packages.
Package ids are the project names with the `GoldBull.` prefix.

| Project | Contents | Runs |
|---|---|---|
| `Ui.Abstractions` | what modules and shells agree on: `UiModule`, `UiNavItem`, `UiNavGroup`, `UiCommand`, `UiDownstreamApi`, `IUiPermissionProvider`, `IApiCredentialProvider`, `IUiSignInActions`, `IUiRequestPreferences`, `IUiPreferenceStore`, `UiPreferenceKey<T>`, `IUiDocumentIcon`, `UiHostEndpoints`. No package reference. | server and browser |
| `Ui` | the component kit on Lumeo, its style sheet `ui.css` and its copies of CodeMirror and ECharts, `AddUiModule`, `AddUiPreferences`, `AddUiApiClient<T>`, `AddUiBrowserSignIn`, `VerifyUiHost`. No theme, colour or font. | server and browser |
| `Ui.Shell` | the default shell: layout, navigation, command palette, appearance menu, colour scheme and fonts (`AddUiShell`, `AddUiShellWebAssembly`) | server and browser |
| `Ui.Shell.Server` | the server half of a shell: sign-in, tokens and the forwarding of the browser's API calls (`AddUiShellServer`, `MapUiShellServer<TDocument>`). It references `Ui.Abstractions` only, so another shell can use it. | server |

A **module** adds pages and navigation entries to a shell. The repository has two: `Workflow.Ui` (the workflow screens)
and `Workflow.Ui.Approvals` (the approval inbox, [opt-in](workflow-screens.md#approval-inbox-opt-in)).

**Trimming and AOT.** `Ui` and `Ui.Shell` are marked trimmable and AOT-compatible, so a WebAssembly publish cuts what it
does not use of them. The native AOT compiler still reports warnings for an application that includes them, and they come
from Lumeo and Blazor, not from calls in these two packages:

- IL3050 for `Enum.GetValues(Type)`: Blazor keeps every member of a component type, the nested enums of Lumeo's
  components included. It is reported on the render methods that open such a component, those of `Ui` and `Ui.Shell` too.
- IL2110 and IL2111 in Lumeo's overlay provider, which hosts the dialogs.
- IL2072 and IL3050 inside the Blazor framework.

The two have not been run as a native AOT binary.

## 2. Getting started in a new project

You need .NET 10, the GoldBull packages ([§11](#11-publishing-the-packages)) and, outside the Development
environment, an OpenID Connect identity provider. The steps build a host in the Server render mode.

**1. Project.**

```bash
dotnet new web -o Contoso.Ops
cd Contoso.Ops
dotnet add package GoldBull.Ui.Shell
dotnet add package GoldBull.Ui.Shell.Server
dotnet add package GoldBull.Workflow.Ui      # only for the workflow screens
```

The packages add their namespaces, and those of Lumeo (`Lumeo`, `Lumeo.Services`), as global usings, which is why the
code below has none. Set `DisableAutoUsings` to `true` to switch that off. A host with **no `.razor` file of its own** also needs
`<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>`.

**2. `Program.cs`.**

```csharp
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddUiShell(options =>
{
	options.ProductName = "Contoso Ops";
	options.StartPage = "hubs";
});
builder.AddUiShellServer("Authentication");
builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly) { NavItems = [new("Reports", "reports")] });
builder.Services.AddWorkflowUi(builder.Configuration);

WebApplication app = builder.Build();

app.Services.VerifyUiHost(typeof(Program).Assembly);
app.UseHttpsRedirection();
app.MapUiShellServer<ShellDocument>();

await app.RunAsync();
```

`VerifyUiHost` stops the host at start when a needed service is missing. It also compares the routes of the pages of the
registered modules and, because the host passes `typeof(Program).Assembly`, of the host's own pages: two pages that answer one
route are named, both and the route, in the exception. `StartPage` is `hubs` here, the entry page of the workflow
screens at the application base; the shell sample, which holds other modules, mounts the screens at `workflow` and
sets `StartPage` to `workflow`, as it does for its browser project.

`AddUiShell` registers what the layout needs: Lumeo's services (`AddLumeo`), the
[preferences store](#user-preferences) and the authentication state; the layout of the shell renders Lumeo's overlay and
toast providers. `MapUiShellServer<TDocument>` adds the error pages, authentication, authorization and anti-forgery to the pipeline and
maps the static assets, the pages of every module, the sign-in endpoints and the API forwarder. Call it once and add
none of these again. Behind a reverse proxy, see [Behind a reverse proxy](#behind-a-reverse-proxy): the host takes the
path prefix and the other forwarded values itself, with no call of yours.

**3. A page of your own.** The router of the shell searches the shell's assembly and those of the registered modules, so
the pages of your host are a module too (step 2). `_Imports.razor`:

```razor
@using Microsoft.AspNetCore.Authorization
@using Microsoft.AspNetCore.Components.Web
@using GoldBull.Ui.Components
```

`Reports.razor`:

```razor
@page "/reports"
@attribute [Authorize]

<PageTitle>Reports</PageTitle>
<PageHeader Title="Reports" />
```

`PageHeader` renders the page's only `h1`.

**4. Configuration.** `appsettings.json`:

```jsonc
{
  "Ui": { "RenderMode": "Server" },
  "Authentication": {
    "Mode": "Oidc",
    "Oidc": {
      "Authority": "https://identity.contoso.example",
      "ClientId": "contoso-ops",
      "ClientSecret": "",                 // from user secrets or the environment, never from the repository
      "Scope": "openid profile"
    }
  },
  "WorkflowApi": { "BaseAddress": "https://workflow-api.contoso.example" },
  "WorkflowUi": { "DefaultTaskHub": "default", "BasePath": "" }
}
```

To try the host without an identity provider, add `appsettings.Development.json`:

```json
{ "Authentication": { "Mode": "Development" } }
```

`Development` signs every request in as one fixed user, sends no credential to any API (so the API has to accept calls
without one), and stops the host at startup outside the Development environment.

**5. Identity provider.** Register a client for the authorization code flow with PKCE and refresh tokens
(`offline_access` is added to the requested scopes). Redirect URI `https://<host>/signin-oidc`, post-logout redirect URI
`https://<host>/signout-callback-oidc`, and `https://<host>/signout-oidc` if the provider signs out through the front
channel. The answer needs a `sub` claim and an access token. Serve the host over **https**: the sign-in cookie is secure.
Behind a proxy the addresses are the public ones, path prefix included ([Behind a reverse proxy](#behind-a-reverse-proxy)).

**6. Run** with `dotnet run --launch-profile https`: the first launch profile of a new project serves http only, and the
identity provider of step 5 knows the https address. The root address leads to `StartPage`, and `hubs` is the entry
page that leads to the dashboard of a task hub.

## 3. WebAssembly render mode

`Ui:RenderMode` is `Server` (default) or `WebAssembly`, and applies to every page of the application. WebAssembly is
**hosted**: the same server host signs users in and forwards the browser's API calls, and a second project holds what
runs in the browser. A static-files-only deployment is not supported.

Browser project:

```xml
<Project Sdk="Microsoft.NET.Sdk.BlazorWebAssembly">
	<PropertyGroup>
		<TargetFramework>net10.0</TargetFramework>
		<StaticWebAssetProjectMode>Default</StaticWebAssetProjectMode>
		<NoDefaultLaunchSettingsFile>true</NoDefaultLaunchSettingsFile>
	</PropertyGroup>
</Project>
```

Add its packages from its folder. The WebAssembly package is referenced directly, or the SDK writes no boot files, and in
the version of the target framework: without `--version` the newest one is added, which may target a newer framework, and
then the restore succeeds and the build fails.

```bash
dotnet add package Microsoft.AspNetCore.Components.WebAssembly --version "10.0.*"
dotnet add package GoldBull.Ui.Shell
dotnet add package GoldBull.Workflow.Ui      # only for the workflow screens
```

Its `Program.cs` registers the shell and the modules again, because the browser renders from its own services:

```csharp
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddUiShell(options =>
{
	options.ProductName = "Contoso Ops";
	options.StartPage = "hubs";
});
builder.Services.AddUiShellWebAssembly();
builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly) { NavItems = [new("Reports", "reports")] });
builder.Services.AddWorkflowUi(builder.Configuration);

await builder.Build().RunAsync();
```

Then:

- Move your pages and their `_Imports.razor` into the browser project (or an assembly it loads), and name that assembly
  in the host's module: `typeof(Reports).Assembly`, with a `using` for its namespace. The module id is the same on both
  sides.
- Reference the browser project from the host, and set `Ui:RenderMode` to `WebAssembly` there.
- A host whose pages have all moved out has no `.razor` file of its own left, so it needs
  `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` (step 1 of [§2](#2-getting-started-in-a-new-project)).
  Without it `_framework/blazor.web.js` answers 404 and no page becomes interactive.
- Give the browser project its own `wwwroot/appsettings.json`, with `WorkflowUi:DefaultTaskHub` and, when the host sets
  one, the same `WorkflowUi:BasePath`. It needs no `WorkflowApi:BaseAddress`: its calls go to the host.

`AddUiShellWebAssembly` is `AddUiBrowserSignIn` of the component kit, which a shell of your own can call directly. What
behaves differently is in [`webassembly.md`](webassembly.md).

**Known limit.** On a fresh browser start the WebAssembly mode can fail to download some of the framework files: the
browser rebuilds its certificate verifier while many requests wait on one HTTP/2 connection, and the requests that
have not been sent yet fail. Blazor's loader does not retry a file, so the page never starts and the shell shows
"Something went wrong. Reload". One click on Reload recovers it.

## 4. Settings

### Configuration keys

| Key | Meaning |
|---|---|
| `Ui:RenderMode` | `Server` (default) or `WebAssembly`. Read by `AddUiShell` and `AddUiShellServer`; any other value stops the host. |
| `Ui:UseFontCdn` | `false` (default) or `true`; sets `UiShellOptions.UseFontCdn` ([§10](#10-fonts)). Code wins over it. |
| `Authentication:Mode` | Required: `Oidc` or `Development`. The section path is the argument of `AddUiShellServer`. |
| `Authentication:Oidc:Authority`, `:ClientId` | Required in `Oidc` mode. |
| `Authentication:Oidc:ClientSecret` | Omit for a public client. |
| `Authentication:Oidc:Scope` | Default `openid profile`. `openid`, `offline_access` and the scopes of the registered APIs are added. |
| `Authentication:Oidc:NameClaimType`, `:RoleClaimType` | Default `name` and `role`. Claim names are not translated. |

### `UiShellOptions`

Set through the delegate of `AddUiShell`, in the browser project too: the server renders the document and the browser
(in the WebAssembly render mode) the layout.

| Property | Meaning |
|---|---|
| `ProductName` | Name in the top bar and default page title (`Application`). |
| `LogoPath` | Image beside the name, relative to the application base. |
| `FaviconPath` | Icon of the tab and of bookmarks, relative to the application base. `null` (default) links the neutral icon of the package, `_content/GoldBull.Ui.Shell/favicon.svg`; an empty string links an empty icon, so that the browser asks for none. The document always links one, because a browser without it asks the server for `/favicon.ico`, which the shell does not serve. The server's value counts. The two pages that the server half writes itself (the confirmation of a sign-out and the page for a refused user) link the same icon by the same rules: `AddUiShell` registers an `IUiDocumentIcon` for them, and a host without a shell gets an empty icon. |
| `StartPage` | Where the root address leads; without it the root shows the product name. `hubs` for a host with only the workflow screens at the application base. |
| `Appearance` | What a user can choose about the look, and what applies without a choice: `Modes`, `Schemes`, `Styles`, `BaseColors`, `Radii` and `Default` ([§9](#9-theming)). The property is read-only; set its members. |
| `UseFontCdn` | Load the fonts from Google Fonts, with the package copies as the fallback (`false`). |
| `RenderMode` | Interactive render mode; set from `Ui:RenderMode`. |
| `AppBarEnd`, `NavHeader`, `NavFooter`, `Footer` | Content slots: end of the top bar before the appearance and user menus, above and below the navigation, page footer. |

### `UiShellServerOptions`

Timings and forwarding, set with `builder.Services.Configure<UiShellServerOptions>(...)`.

| Property | Default | Meaning |
|---|---|---|
| `SessionIdleTimeout` | 8 hours | How long a sign-in survives without use. |
| `SessionMaximumLifetime` | 8 hours | How long a sign-in lasts at most, however much it is used. |
| `SessionRevalidationInterval` | 1 minute | How often an open Blazor Server circuit checks that its sign-in still exists. |
| `ForwarderActivityTimeout` | 100 seconds | How long a forwarded call may be idle; a request that accepts `text/event-stream` is exempt. |
| `TokenRequestTimeout` | 30 seconds | How long the server waits for the identity provider when it needs an access token; on expiry the forwarder answers `503 Service Unavailable`. |
| `ForwarderAdditionalRequestHeaders` | none | Request headers a forwarded call carries besides the built-in list. |

### Behind a reverse proxy

A reverse proxy in front of a shell host may end TLS, serve the application under a path prefix, answer for another host
name, or do all three. It says so in the `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host` and
`X-Forwarded-Prefix` headers. `AddUiShellServer` applies them before anything else the host does, in every host that
calls it, so the host needs no code for it. The standard `Forwarded` header is not read.

Configure it under `Ui:Proxy`. A value that cannot be read stops the host while it starts and names the key.

| Key (`Ui:Proxy:`) | Default | Meaning |
|---|---|---|
| `PathBase` | none | The path prefix of a proxy that **keeps** it in the request, such as `/app001`. It starts with one `/`, does not end with it and holds no `?`, `#`, control character or `.` or `..` segment. |
| `KnownProxies` | none | IP addresses of trusted proxies, besides the loopback ones. |
| `KnownIPNetworks` | none | Address ranges of trusted proxies in CIDR notation, besides the loopback ones. The host bits are ignored: `10.1.7.5/16` is `10.1.0.0/16`. |
| `AllowedHosts` | any | The host names a forwarded host may name; `*.contoso.example` covers the subdomains. A forwarded host outside the list is not applied. Set it in production. |
| `ForwardLimit` | `1` | How many proxies in a row are read from the headers; at least 1. |
| `TrustLoopback` | `true` | Whether a proxy on the same machine (`::1` and `127.0.0.0/8`) is trusted. |

```json
{ "Ui": { "Proxy": {
  "KnownProxies": [ "10.0.0.5" ],
  "KnownIPNetworks": [ "10.1.0.0/16" ],
  "AllowedHosts": [ "apps.example.com" ],
  "ForwardLimit": 1
} } }
```

**Who is trusted.** Only the headers of a trusted sender are applied; those of anyone else are ignored. Nothing is trusted
that was not configured, with one default: `TrustLoopback` is `true`, like the framework's own forwarded-headers
middleware, so a forwarded header from a process on the same machine is applied. A request without forwarded headers is
not changed. With `TrustLoopback=false` and neither list set, no forwarded header is read at all. Do not set
`ASPNETCORE_FORWARDEDHEADERS_ENABLED`: it makes the framework trust the headers of every sender.

**Path prefix.** The two kinds of proxy are configured differently:

- A proxy that **strips** the prefix sends it in `X-Forwarded-Prefix`. A trusted one needs no setting in the application.
- A proxy that **keeps** the prefix needs `Ui:Proxy:PathBase`. A proxy that keeps it and also sends the header with the
  same value does not double it. A request whose path does not start with `PathBase` is served unchanged, so block direct
  access to the host if it must answer only below the prefix.

A host that calls `UsePathBase` itself calls `UseRouting` after it, before `MapUiShellServer`, and then does not set
`Ui:Proxy:PathBase`.

A value of `X-Forwarded-Prefix` that is no path prefix is ignored, also from a trusted proxy, which may pass on what its
client sent: `/` alone, one that starts with `//` or `/\`, also after percent-decoding, and one with a `.` or `..`
segment.

**Two proxies in a row.** Trust both and set `ForwardLimit` to 2. An outer proxy that strips its prefix and sends
`X-Forwarded-Prefix`, with an inner one that keeps its own prefix (named in `PathBase`) and passes the headers of the
outer one on, adds up to `/outer/app001`. Two proxies that **both** strip and both send `X-Forwarded-Prefix` are not
supported: the host takes only one of the two prefixes.

**YARP.** `PathRemovePrefix` sends no `X-Forwarded-Prefix` by itself, so write the header:

```csharp
RouteConfig route = new RouteConfig
{
	RouteId = "app001",
	ClusterId = "app001",
	Match = new RouteMatch { Path = "/app001/{**rest}" },
}
	.WithTransformPathRemovePrefix("/app001")
	.WithTransformXForwarded(xPrefix: ForwardedTransformActions.Off)
	.WithTransformRequestHeader("X-Forwarded-Prefix", "/app001", append: false);
```

**Identity provider.** Register the public addresses, prefix included: `https://<public host>/<prefix>/signin-oidc`, post-logout
`https://<public host>/<prefix>/signout-callback-oidc` and, for a front-channel sign-out,
`https://<public host>/<prefix>/signout-oidc`. They are right only when the host applies the forwarded protocol, host and
prefix, so the proxy has to be trusted.

**Sign-in.** A return address never leaves the path prefix: one outside it, or one with a dot segment (also encoded, or
written with a backslash), leads to the root of the application below the prefix. The sign-in cookie is always secure; the
anti-forgery cookie is secure when the request is HTTPS, which behind a proxy that ends TLS it is once the forwarded
protocol is applied. A host that redirects to HTTPS does so after the forwarded headers; a proxy that ends TLS and does not
send `X-Forwarded-Proto`, or is not trusted, is redirected again and again.

**With a base path of the screens.** The two settings are independent: the workflow screens are at
`<PathBase>/<WorkflowUi:BasePath>/hubs/{hub}`, for example `/app001/workflow-next/hubs/{hub}/instances`.
`UiShellOptions.StartPage` is set in code, not by configuration, and the shell does not move it with the screens. The
repository's apps (`Apps.Workflow.Server` and `Apps.Workflow.Wasm`) compute it from `WorkflowUi:BasePath`
(`new WorkflowUiUrls(basePath).Dashboard`: the base path, or `hubs` for the empty one), so `/app001/` and the brand link of
the header follow the screens; the browser project reads the base path of its own `wwwroot/appsettings.json`. A host of its
own does the same, or names the base path (`workflow-next`) as `StartPage`; one that keeps `hubs` and moves the screens
sends both to a page that does not exist.

**What the deployment has to provide:**

- WebSockets, for the circuit of the Server render mode; without the upgrade the circuit falls back to long polling.
- No buffering and no short idle timeout for server-sent events: the live updates of the WebAssembly render mode come
  through `_api/...` as an event stream, with a heartbeat every 15 seconds by default. A proxy that holds the stream stops
  the updates.
- With replicas, every request of a user on one replica (sticky sessions): the tokens of a sign-in are in the memory of
  the node that made it. The replicas also share their data protection keys.
- Cookies of its own for each application on one host. They are scoped to the path prefix, but those of an application at
  the root of the host reach every other one. The names are set in code (`CookieAuthenticationOptions` of the `Cookies`
  scheme, `AntiforgeryOptions`).
- The knowledge that local storage belongs to the origin: applications on one host share what the browser keeps there, such
  as preferences and saved filters. A remembered task hub that is not in the user's list is ignored.
- A `LogoPath` and `FaviconPath` that do not start with `/`, so that they stay below the prefix.

**The workflow API host** is not part of this: it adds no forwarded-header handling and reads no `Ui:Proxy` setting, so a
host of the API behind a proxy configures that itself. The one thing the API does by itself is for ids that hold an encoded
slash, behind a proxy that strips the path base the API host set: it reads them from the request target as the proxy sent
it, which has to hold that whole path base or none of it, and answers `404 Not Found` otherwise. A browser reaches the API
through the forwarder of the application, which the settings above cover.

**Not covered by a test:**

- The HTTPS redirect of a proxy that ends TLS; the tests' proxy only says `https` in `X-Forwarded-Proto`.
- Several replicas and sticky sessions.
- The preference cookie behind a proxy.
- A non-empty `WorkflowUi:BasePath` behind a proxy in the WebAssembly render mode.
- A real browser behind a proxy that keeps the prefix; the browser tests use one that strips it.
- A workflow API host behind a proxy.

## 5. Sign-in and API calls

**Sign-in is on the server.** In `Oidc` mode it is a cookie plus OpenID Connect (authorization code flow with PKCE and a
refresh token). Tokens stay in the memory of the server, never in the cookie or the browser, so one node serves a user
and a restart signs everybody out.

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
the button of the top bar.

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
- A browser that blocks or has filled local storage raises no error: the value lasts for the circuit or the tab.

**Stored values are input from outside the application**: a user or a script can change them. A value that cannot be read
as the type of its key counts as not there, but one that can be read may still be anything of that type. Check it against
what the application allows before it decides something or is rendered.

**Your own store**, for example in a database, implements `IUiPreferenceStore` and is registered as a scoped service.
The shell's appearance menu logs a failure of the store and keeps the page as it is; other components do not all catch
one, so a store handles what it can itself.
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
`workflow.hubs.list` ([Listing task hubs](workflow-screens.md#9-authentication)).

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
`Workflow.Ui` ([`../src/workflow/Ui/README.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/src/workflow/Ui/README.md)), shipped in its package, is the checklist.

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
  [`VENDORED_VERSIONS`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/src/foundation/Ui/wwwroot/vendor/VENDORED_VERSIONS),
  and
  [`Sync-UiVendorAssets.ps1`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/scripts/pwsh/Sync-UiVendorAssets.ps1)
  regenerates the folder. The licence texts are packed with the files.
- `ShellDocument` sets `window.lumeoCdn` (`codeMirrorBase`, `echarts`) to the copies before any script of Lumeo runs, so
  Lumeo's own editor and chart components in your pages use them too. A document of your own sets the same.
- A `JsonEditor` of your own pages can take CodeMirror from elsewhere with its `EsmBase` parameter, a folder that serves
  the modules under the same names. The editors inside `SchemaForm` and the workflow screens, and the charts of the
  workflow dashboard, always use the packaged copies. A `Content-Security-Policy` then has to allow the other origin
  under `script-src`.
- The kit also ships a Blazor JavaScript initializer, `GoldBull.Ui.lib.module.js`, which every application that
  references the package loads from its own origin. It lets Enter and the space bar open and choose in a drop-down.

**Content-Security-Policy.** `ShellDocument` has inline scripts (`window.lumeoCdn`, and one that hands the rendered
appearance to Lumeo's theme script) and a `style` attribute on `<html>`, and Lumeo's components set styles on elements. A
policy has to allow them; the shell adds no nonce.

### Your own document

A host that needs more in the document writes its own root component around `ShellFonts` and `ShellRoutes`;
`ShellDocument` is the one the shell provides.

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
`PATH` ([build commands](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/development-process.md#build-commands)).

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
  ([`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#rule-3-global-usings-for-public-folders)).
- The packed props of `Ui` add the global usings `Lumeo` and `Lumeo.Services` to a consumer, those of `Ui.Shell` add
  `Lumeo`. `Lumeo` and its dependencies arrive transitively.
- The `Ui.Shell` package also carries the font notice, `THIRD-PARTY-NOTICES.Fonts.md`.

## 12. Samples and tests

Contributor material, moved to [docs/dev/ui/shell.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/shell.md#12-samples-and-tests).

## 13. Related docs

- [`workflow-screens.md`](workflow-screens.md) — the workflow screens.
- [`webassembly.md`](webassembly.md) — what differs in the WebAssembly render mode.
- [`design-tokens.md`](design-tokens.md) — the theming contract and the default colour scheme.
- [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#blazor-ui-layering) — layering rules of these projects.
