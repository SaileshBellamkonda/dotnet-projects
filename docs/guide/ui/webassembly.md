# Workflow UI — WebAssembly render mode

> **Scope**: what differs when the workflow screens run in the browser: the host project and its browser half
> `Apps.Workflow.Wasm`, configuration, sign-in, API calls, deployment and tests. Pages, control actions, the run graph,
> logs and theming are the same in both render modes and are documented once, in [`workflow-screens.md`](workflow-screens.md).
> Building your own application in this mode: [`shell.md`](shell.md#3-webassembly-render-mode).

## Table of Contents
1. [Overview](#1-overview)
2. [Project layout](#2-project-layout)
3. [Configuration](#3-configuration)
4. [Authentication](#4-authentication)
5. [API calls and CORS](#5-api-calls-and-cors)
6. [Hosting and deployment](#6-hosting-and-deployment)
7. [What behaves differently](#7-what-behaves-differently)
8. [Testing strategy](#8-testing-strategy)
9. [Related docs](#9-related-docs)

---

## 1. Overview

The WebAssembly render mode is **hosted**. `Apps.Workflow.Server` stays the one process that is deployed and run: it
signs users in, renders each page ahead, serves the browser application and forwards the browser's API calls.
`Apps.Workflow.Wasm` is what runs in the browser. It is not started on its own, and a static-files-only deployment is
not supported.

`Ui:RenderMode` chooses the mode, for every page of the host: `Server` (default) or `WebAssembly`. Setting the mode up
in an application of your own is in [`shell.md`](shell.md#3-webassembly-render-mode).

## 2. Project layout

Contributor material, moved to [docs/dev/ui/webassembly.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/webassembly.md#2-project-layout).

## 3. Configuration

The browser project reads its own `wwwroot/appsettings.json`, not the host's configuration. `WorkflowUi:DefaultTaskHub`
and `WorkflowUi:BasePath` are settings both sides must share: the same value in the host's configuration and in that file
([the base path](workflow-screens.md#the-base-path)).

Contributor material, moved to [docs/dev/ui/webassembly.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/webassembly.md#3-configuration).

## 4. Authentication

All sign-in is on the host, exactly as in the Server render mode, and no token reaches the browser: see
[sign-in and API calls](shell.md#5-sign-in-and-api-calls). `AddUiShellWebAssembly` is `AddUiBrowserSignIn` of the
component kit, so a shell of your own can use the same browser half.

## 5. API calls and CORS

The browser calls `_api/workflow/...` on its own host with the anti-forgery header `X-UI-CSRF`. The forwarder accepts
only a signed-in user, adds the user's token and calls the workflow API at `WorkflowApi:BaseAddress`. It passes on only
the request headers an API call needs and does not buffer the answer
([`shell.md`](shell.md#5-sign-in-and-api-calls)).

**The workflow API needs no CORS for this**, since no browser calls it. `WorkflowApi:Cors:AllowedOrigins` of the API is
only for a browser client of your own that calls the API directly; the API refuses to start with `*` in it
([REST API](../workflow/rest-api-and-clients.md#5-hosting-it)).

## 6. Hosting and deployment

Contributor material, moved to [docs/dev/ui/webassembly.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/webassembly.md#6-hosting-and-deployment).

## 7. What behaves differently

- **The first visit** downloads the .NET runtime and the application. Until then the page the host rendered is shown
  but does not react.
- **Permission providers** of your own modules run in the browser as well, and see only the name and roles of the user.
- **Preferences** work in the browser as on the server ([user preferences](shell.md#user-preferences)): the default store
  is the browser's `localStorage`, and a server-visible value also goes into a cookie, which the host reads when it
  renders a page ahead. A store of your own is registered in both projects. **Saved filters** are kept apart by user name,
  because the browser has no other identifier.
- **Scripts** come from the host, as in the Server render mode: the editor and the charts load from the
  [packaged copies](shell.md#third-party-scripts), and the browser application calls no other host for them.
- **Trimming.** A publish trims the browser application with the defaults of the WebAssembly SDK: assemblies marked as
  trimmable are cut, yours stays whole. `Apps.Workflow.Wasm` claims no trimming or NativeAOT compatibility
  (`IsAotCompatible` is `false`), because not all Lumeo packages are annotated for it; the SDK suppresses the trim
  warnings by default, so a warning-free publish does not mean there are none. `AddUiShellWebAssembly` keeps the pages
  and the root component of the shell that only the server's document names.
- **Headers.** A request header a client adds reaches the API only if the forwarder passes it on
  (`UiShellServerOptions.ForwarderAdditionalRequestHeaders`).
- **Live updates** ([`workflow-screens.md`](workflow-screens.md#live-updates)) work as on the server, with the same choice in the
  toolbar and the same chip. The differences: the events stream is a response body that the browser's `HttpClient` reads as
  it arrives, which .NET 10 does by default, so no handler is registered
  (`SetBrowserResponseStreamingEnabled` is not called; `WasmLiveUpdateTests` shows that it is not needed, since a pushed
  change reaches the page with nothing else to carry it). The stream goes through the forwarder, which drops its activity
  timeout for `Accept: text/event-stream`.
  Without the stream the default interval is 5 seconds, not 2. The choice is kept in the user's preferences, as it is on
  the server. A WebAssembly tab holds one stream, as a circuit does.
- **Pages of a host's own** that run in the browser live in an assembly the browser project loads.

## 8. Testing strategy

Contributor material, moved to [docs/dev/ui/webassembly.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/ui/webassembly.md#8-testing-strategy).

## 9. Related docs

- [`workflow-screens.md`](workflow-screens.md) — pages, control actions, the run graph and logs: identical in this mode.
- [`shell.md`](shell.md) — the shell, sign-in, the forwarder, theming and publishing.
- [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#blazor-ui-layering) — the layering rules this project layout follows.
