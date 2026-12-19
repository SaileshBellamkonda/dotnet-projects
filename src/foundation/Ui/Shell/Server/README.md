# GoldBull.Ui.Shell.Server

The server half of a Blazor shell: sign-in with a cookie and OpenID Connect, access tokens kept on the server and
refreshed, and forwarding of the browser's API calls with the user's token. It depends on neither the component kit nor
a particular shell, so you can use it with a layout of your own.

## Install

```bash
dotnet add package GoldBull.Ui.Shell.Server
```

## Usage

```csharp
using GoldBull.Ui.Shell.Server;

builder.AddUiShellServer("Authentication");

WebApplication app = builder.Build();
app.MapUiShellServer<HostDocument>();   // your root component, or ShellDocument of GoldBull.Ui.Shell
```

`appsettings.json`:

```json
{
  "Authentication": {
    "Mode": "Oidc",
    "Oidc": {
      "Authority": "https://identity.contoso.example",
      "ClientId": "contoso-ops",
      "ClientSecret": ""
    }
  }
}
```

`"Mode": "Development"` signs every request in as one fixed user and is refused outside the Development environment.

`MapUiShellServer` adds the error pages, authentication, authorization and anti-forgery, and maps the static assets, the
module pages, the sign-in endpoints and the API forwarder. Call it once and do not add these again. Settings for a
reverse proxy are under `Ui:Proxy`.

## What you also need

- An ASP.NET Core application and an OpenID Connect identity provider (authorization code flow with PKCE and refresh
  tokens).
- `GoldBull.Ui.Abstractions` is installed with this package.
- Tokens are held in memory, so with several replicas each user needs sticky sessions, unless you call
  `AddUiShellServerDistributedSessions` with an `IDistributedCache` and a shared data-protection key ring: the sign-ins are
  then kept, encrypted, in that cache and survive a restart. See the
  [UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell-sign-in-modules-and-theming.html#sharing-sign-ins-between-nodes).

## Security headers

`MapUiShellServer` sends `Content-Security-Policy` (with a nonce for each request), `X-Content-Type-Options`,
`Referrer-Policy`, `X-Frame-Options` and, over HTTPS, `Strict-Transport-Security`. They are set under
`Ui:SecurityHeaders`, and `Enabled = false` switches them off. A document of your own reads `IUiRequestNonce`. See the
[UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html#uisecurityheadersoptions).

## Documentation

[UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html)
