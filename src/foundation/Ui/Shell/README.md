# GoldBull.Ui.Shell

The default application shell for Blazor UI modules: top bar, navigation, command palette (Ctrl+K), an appearance menu
(light and dark, colour schemes) and fonts, with a phone layout for narrow screens. It works in the Server and the
WebAssembly render modes.

## Install

```bash
dotnet add package GoldBull.Ui.Shell
dotnet add package GoldBull.Ui.Shell.Server   # in the server host: sign-in and API forwarding
```

## Usage

`Program.cs` of a server host:

```csharp
using GoldBull.Ui;
using GoldBull.Ui.Shell;
using GoldBull.Ui.Shell.Server;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddUiShell(options =>
{
    options.ProductName = "Contoso Ops";
    options.StartPage = "reports";
});
builder.AddUiShellServer("Authentication");
builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly) { NavItems = [new("Reports", "reports")] });

WebApplication app = builder.Build();

app.Services.VerifyUiHost(typeof(Program).Assembly);
app.UseHttpsRedirection();
app.MapUiShellServer<ShellDocument>();

await app.RunAsync();
```

A host with no `.razor` file of its own needs `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>`. For
WebAssembly, the browser project also calls `AddUiShell` and `AddUiShellWebAssembly`.

## What you also need

- .NET 10, and an OpenID Connect identity provider outside the Development environment (configured in the
  `Authentication` section).
- `GoldBull.Ui`, `GoldBull.Ui.Abstractions` and Lumeo are installed with this package.
- The workflow screens, if wanted, are in `GoldBull.Workflow.Ui`.
- The security headers and the nonce of the shell host are in `GoldBull.Ui.Shell.Server`; see the
  [UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html#uisecurityheadersoptions).

## Documentation

- [UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html): getting
  started, configuration, reverse proxies, theming and fonts
- [WebAssembly render mode](https://saileshbellamkonda.github.io/dotnet-projects/ui/webassembly.html)
