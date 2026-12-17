# WebAssembly render mode — contributor notes

## 2. Project layout

```
src/apps/Workflow/Server/   Apps.Workflow.Server.csproj   the host, for both render modes; references the Wasm project
src/apps/Workflow/Wasm/     Apps.Workflow.Wasm.csproj     the browser half: Program.cs and wwwroot/appsettings.json
```

`Apps.Workflow.Wasm` is a `Microsoft.NET.Sdk.BlazorWebAssembly` project with
`StaticWebAssetProjectMode=Default`, so that its assets are part of the host's. It references `Ui.Shell`, `Workflow.Ui`
and `Microsoft.AspNetCore.Components.WebAssembly`. It has no pages of its own: they are in `Workflow.Ui`, and the
document and the router come from the shell. The page assembly the browser registers is the generated one:
`AddWorkflowUi` in the browser builds the routable classes from its own `WorkflowUi:BasePath` when the application starts
([how](workflow-screens.md#routes-are-built-when-the-application-starts)).

Its `Program.cs` registers the same modules as the host, with the browser half of sign-in:

```csharp
string startPage = new WorkflowUiUrls(builder.Configuration.GetSection(WorkflowUiOptions.SECTION_NAME)[nameof(WorkflowUiOptions.BasePath)] ?? string.Empty).Dashboard;

builder.Services.AddUiShell(options =>
{
	options.ProductName = "Workflow";
	options.StartPage = startPage;
});
builder.Services.AddUiShellWebAssembly();
builder.Services.AddWorkflowUi(builder.Configuration);
```

## 3. Configuration

The host (`appsettings.json` of `Apps.Workflow.Server`) holds what [the workflow screens configuration](../../guide/ui/workflow-screens.md#3-configuration)
lists, with `Ui:RenderMode` set to `WebAssembly`. The launch profile "Apps.Workflow.Server (WebAssembly)" sets it:

```bash
dotnet run --project src/apps/Workflow/Server --launch-profile "Apps.Workflow.Server (WebAssembly)"
```

The browser has a configuration of its own, `wwwroot/appsettings.json` of `Apps.Workflow.Wasm`:

```json
{
	"WorkflowUi": {
		"DefaultTaskHub": "default"
	}
}
```

The app sets no `BasePath`, as the host does not: both sides then mount the screens at the application base. A host that sets
one sets the same value here, because the browser builds its own routes and computes its own start page.

- It needs no `WorkflowApi:BaseAddress`: the calls go to the host, which knows where the API is.
- `WorkflowUi` options are set here too, because the browser renders the screens from its own services. Keep them equal
  to the host's, which renders each page first. So are `WorkflowApi:RequestTimeout` and `WorkflowApi:LongRequestTimeout`:
  how long a call waits for the host's forwarder to answer, 30 seconds by default and 10 minutes for the calls that run long.
- The file is downloaded by the browser, so it holds no secret.

## 6. Hosting and deployment

Publish and run the host; its output includes the browser application:

```bash
dotnet publish src/apps/Workflow/Server -c Release
```

Everything in [the shell guide](../../guide/ui/shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls) about one node serving a user applies: the host is a
real server in this mode too. Both projects set `IsAotCompatible` to `false`: neither is trimming or NativeAOT safe.

**Trimming.** The publish trims with the defaults of the WebAssembly SDK (no trimmer roots, `TrimMode=partial`), which
also suppress the analysis warnings, so a publish without warnings proves nothing about them. To see them:

```bash
dotnet publish src/apps/Workflow/Wasm/Apps.Workflow.Wasm.csproj -c Release -f net10.0 \
  -p:SuppressTrimAnalysisWarnings=false -p:TrimmerSingleWarn=false
```

What is left should come from Lumeo, Lumeo.Charts and the framework, never from this repository's code. Types that only
the server's document names (`ShellRoutes`, the not-found and error pages) are kept by `[DynamicDependency]` attributes
on `AddUiShellWebAssembly`; a new one of that kind needs its own.

## 8. Testing strategy

The component tests of `test/workflow/Ui/` cover the screens for both modes. What only a browser can show is in
`test/apps/Workflow/Wasm/Selenium/` (Chrome), which runs `Apps.Workflow.Server` with `Ui:RenderMode` set to
`WebAssembly` against an API over a fake store, both on real ports:

- `WasmWorkflowBrowserTests`: click-through round trips with the screens running in the browser;
- `WasmOidcBrowserTests`: a sign-in through a test identity provider, and browser calls that reach a secured API with
  the user's token through the forwarder;
- `WasmScreenAccessibilityTests`: axe-core on every screen at phone and desktop width, in light and dark;
- `WasmKeyboardTests`: the navigation, selecting and closing a step of the run graph, a confirmed action and a bulk
  action with the keyboard alone;
- `WasmRunScreenTests`: selecting a step, and the logs of an execution and of a step;
- `WasmLiveUpdateTests`: a change pushed over the events stream, shown with no refresh (which is also what proves that the
  browser streams the response), polling when the stream is cut and the stream coming back, the choice of an interval and
  its being remembered, a hidden tab, and the default interval of 5 seconds without a stream;
- `WasmRunGraphPreviewTests`: the step preview on hover and focus, and its dismissal (WCAG 1.4.13);
- `WasmRunGraphMinimapTests`: the minimap frame following pan and zoom;
- `WasmRunExportTests`: the history as JSON and the graph as SVG, saved as files;
- `WasmShellScreenTests`: the navigation at phone and desktop width, and no approval page or entry in a host that did not
  opt in.

The forwarder itself is tested in `test/foundation/Ui/Shell/Server/`.
