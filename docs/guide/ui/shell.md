# UI shell

> **Scope**: building a Blazor application on the shared UI shell (`Ui.Shell` and `Ui.Shell.Server`), hosting UI
> modules in a host of your own, user preferences, theming, fonts, and publishing the packages. The workflow screens themselves are in
> [the workflow screens guide](workflow-screens.md); the dependency rules these projects follow are in
> `docs/dev/architecture.md#blazor-ui-layering`.

## Table of Contents
1. [Projects](#1-projects)
2. [Getting started in a new project](#2-getting-started-in-a-new-project)
3. [WebAssembly render mode](#3-webassembly-render-mode)
4. [Settings](#4-settings)
5. [Sign-in and API calls](shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls)
6. [Modules, navigation and permissions](shell-sign-in-modules-and-theming.md#6-modules-navigation-and-permissions)
7. [Component kit](shell-sign-in-modules-and-theming.md#7-component-kit)
8. [A custom host](shell-sign-in-modules-and-theming.md#8-a-custom-host)
9. [Theming](shell-sign-in-modules-and-theming.md#9-theming)
10. [Fonts](shell-sign-in-modules-and-theming.md#10-fonts)
11. [Publishing the packages](shell-sign-in-modules-and-theming.md#11-publishing-the-packages)
12. [Samples and tests](shell-sign-in-modules-and-theming.md#12-samples-and-tests)
13. [Related docs](shell-sign-in-modules-and-theming.md#13-related-docs)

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

A **module** adds pages and navigation entries to a shell. The repository has three: `Workflow.Ui` (the workflow screens),
`Workflow.Ui.Approvals` (the approval inbox, [opt-in](workflow-screens.md#approval-inbox-opt-in)) and `Dashboards.Ui`
([dashboards](../dashboards/index.md)).

**Trimming and AOT.** `Ui` and `Ui.Shell` are marked trimmable and AOT-compatible, so a WebAssembly publish cuts what it
does not use of them. The native AOT compiler still reports warnings for an application that includes them, and they come
from Lumeo and Blazor, not from calls in these two packages:

- IL3050 for `Enum.GetValues(Type)`: Blazor keeps every member of a component type, the nested enums of Lumeo's
  components included. It is reported on the render methods that open such a component, those of `Ui` and `Ui.Shell` too.
- IL2110 and IL2111 in Lumeo's overlay provider, which hosts the dialogs.
- IL2072 and IL3050 inside the Blazor framework.

The two have not been run as a native AOT binary.

## 2. Getting started in a new project

You need .NET 10, the GoldBull packages ([§11](shell-sign-in-modules-and-theming.md#11-publishing-the-packages)) and, outside the Development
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
// Optional, with an IDistributedCache registered: sign-ins that survive a restart and are shared by several nodes (§5).
// builder.Services.AddUiShellServerDistributedSessions();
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
[preferences store](shell-sign-in-modules-and-theming.md#user-preferences) and the authentication state; the layout of the shell renders Lumeo's overlay and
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
behaves differently is in [the WebAssembly render mode guide](webassembly.md).

**Known limit.** On a fresh browser start the WebAssembly mode can fail to download some of the framework files: the
browser rebuilds its certificate verifier while many requests wait on one HTTP/2 connection, and the requests that
have not been sent yet fail. Blazor's loader does not retry a file, so the page never starts and the shell shows
"Something went wrong. Reload". One click on Reload recovers it.

## 4. Settings

### Configuration keys

| Key | Meaning |
|---|---|
| `Ui:RenderMode` | `Server` (default) or `WebAssembly`. Read by `AddUiShell` and `AddUiShellServer`; any other value stops the host. |
| `Ui:UseFontCdn` | `false` (default) or `true`; sets `UiShellOptions.UseFontCdn` ([§10](shell-sign-in-modules-and-theming.md#10-fonts)). Code wins over it. |
| `Ui:SecurityHeaders:*` | The security headers of every response: `Enabled`, `ContentTypeOptions`, `ReferrerPolicy`, `FrameOptions`, `StrictTransportSecurity`, `ContentSecurityPolicy`, `AdditionalStyleSources`, `AdditionalFontSources` ([`UiSecurityHeadersOptions`](#uisecurityheadersoptions)). |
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
| `Appearance` | What a user can choose about the look, and what applies without a choice: `Modes`, `Schemes`, `Styles`, `BaseColors`, `Radii` and `Default` ([§9](shell-sign-in-modules-and-theming.md#9-theming)). The property is read-only; set its members. |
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

### `UiSecurityHeadersOptions`

The security headers that `MapUiShellServer` sends with every response, bound from `Ui:SecurityHeaders`. They are not in
`UiShellOptions` because `Ui.Shell` runs in the browser too and has no notion of an HTTP response. A value that is not
valid stops the host while it starts and names the key.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | `false` sends none of the headers and no nonce (the opt-out). |
| `ContentTypeOptions` | `nosniff` | `X-Content-Type-Options`. |
| `ReferrerPolicy` | `strict-origin-when-cross-origin` | `Referrer-Policy`. |
| `FrameOptions` | `DENY` | `X-Frame-Options`: `DENY`, `SAMEORIGIN` or empty. Any other value stops the host. |
| `StrictTransportSecurity` | `max-age=31536000` | `Strict-Transport-Security`, sent only for a request over HTTPS and outside the Development environment. It has no `includeSubDomains` or `preload`, which commit a whole domain. |
| `ContentSecurityPolicy` | the default policy below | `Content-Security-Policy`. Each `{nonce}` is replaced by the nonce of the request. A policy that names a `nonce-` source without `{nonce}` stops the host. |
| `AdditionalStyleSources` | none | Sources added to `style-src` of the **default** policy, for example `https://fonts.googleapis.com`. A source with white space, `;` or `,` stops the host. |
| `AdditionalFontSources` | none | Sources added to `font-src` of the default policy, for example `https://fonts.gstatic.com`. |

An empty or `null` value sends no such header. A header that the response already carries is never overwritten, so a host or
a proxy that sets one keeps its own value. While the headers are on, the anti-forgery `X-Frame-Options` is suppressed when
`FrameOptions` is set, and the framework's own `frame-ancestors 'self'` is suppressed when the policy carries
`frame-ancestors`. A policy without it is sent beside the framework's header on the interactive server pages.

The default policy, with the reason of each directive:

- `default-src 'self'`: everything not named below comes from the host itself.
- `script-src 'self' 'nonce-{nonce}'`: scripts are files of the host or carry the nonce of the request, which the two
  inline scripts of `ShellDocument` do. In the WebAssembly render mode `'wasm-unsafe-eval'` is added.
- `style-src 'self' 'nonce-{nonce}' 'sha256-...'`: no inline style element is allowed apart from two. The nonce is for the
  style element that the code editor (CodeMirror) creates, with rules that depend on its extensions, so no hash could name
  them. The hash is that of the one fixed style element that the component kit adds on load, so nothing else can come in by
  it, and it is not `unsafe-inline`. A new version of the kit that changes that text needs a new hash.
- `style-src-attr 'unsafe-inline'`: only the `style` attribute is allowed, because the component library sets inline
  styles from script.
- `img-src 'self' data:`, `font-src 'self' data:`: the images and fonts of the host and data addresses.
- `connect-src 'self'`: with OpenID Connect sign-in the origin of the authority is added, because in the WebAssembly mode a
  request of the page for the sign-in address is answered with a redirect to the identity provider, and the policy checks
  that redirect.
- `object-src 'none'`, `base-uri 'self'`, `frame-ancestors 'none'`.
- `form-action` is left out on purpose: a sign-in form posts to the identity provider, and browsers disagree about whether
  the redirects that follow count against the directive.

`AdditionalStyleSources`, `AdditionalFontSources` and `'wasm-unsafe-eval'` apply to the default policy only. A policy of your
own carries its own `frame-ancestors`, its own sources and the nonce. A host that loads fonts from a font service lists it
in both source lists ([where the fonts come from](design-tokens.md#74-where-the-fonts-come-from)). Behind a
TLS-terminating proxy the host needs the forwarded scheme (see below), or a request over HTTPS looks like plain HTTP and
sends no `Strict-Transport-Security`.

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
  the node that made it, unless the host calls `AddUiShellServerDistributedSessions`
  ([§5](shell-sign-in-modules-and-theming.md#sharing-sign-ins-between-nodes)), where sticky sessions still avoid a refresh race.
  The replicas also share their data protection keys.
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

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls).

## 6. Modules, navigation and permissions

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#6-modules-navigation-and-permissions).

## 7. Component kit

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#7-component-kit).

### User preferences

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#user-preferences).

## 8. A custom host

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#8-a-custom-host).

## 9. Theming

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#9-theming).

### The appearance menu

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#the-appearance-menu).

### Third-party scripts

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#third-party-scripts).

### Your own document

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#your-own-document).

## 10. Fonts

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#10-fonts).

## 11. Publishing the packages

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#11-publishing-the-packages).

## 12. Samples and tests

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#12-samples-and-tests).

## 13. Related docs

Moved to [UI shell: sign-in, modules, components, theming and publishing](shell-sign-in-modules-and-theming.md#13-related-docs).
