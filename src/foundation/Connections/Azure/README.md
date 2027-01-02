# GoldBull.Connections.Azure

Adds the authentication kind `Azure` to the connections of `GoldBull.Connections`. Every attempt of a request carries a
Microsoft Entra ID bearer token.

```csharp
services.AddConnections(configuration);
services.AddAzureConnectionAuthentication();
```

```json
{
  "Connections": {
    "arm": {
      "Type": "http",
      "BaseAddress": "https://management.azure.com/",
      "AllowedSteps": [ "Http/Send" ],
      "Limits": { "AllowedMethods": [ "GET" ], "AllowedPathPrefixes": [ "subscriptions/11111111-2222-3333-4444-555555555555" ] },
      "Auth": {
        "Kind": "Azure",
        "Credential": "ManagedIdentity",
        "Scope": "https://management.azure.com/.default"
      }
    }
  }
}
```

## Settings

All keys are below `Auth`. `Scope` is required with every form.

| `Credential` | Required | Optional |
|---|---|---|
| `ManagedIdentity` | | `ClientId` of a user assigned identity; the system assigned one without it |
| `WorkloadIdentity` | | `TenantId`, `ClientId`; else the variables of the workload |
| `ClientCertificate` | `TenantId`, `ClientId`, `Certificate` | `CertificatePassword` |
| `ClientSecret` | `TenantId`, `ClientId`, `ClientSecret` | |

`Certificate` is one PEM text with the certificate and its private key. Give secrets as references, such as
`secret:env:ARM_CLIENT_SECRET`. There is no `DefaultAzureCredential`: a connection uses the one form it names.

## Behaviour

- A request answered with 401 is sent once more, with a token of a new credential. A managed identity platform can
  answer with the same token again.
- A token or a secret is in no log line and no exception of this package. A failed sign in is reported as
  `SecretUnavailable`, without the text of the token service.
- Azure.Identity calls Microsoft Entra ID and the managed identity endpoint over its own network stack. The network
  settings and the outbound address guard of the connection do not apply to those calls.

The [cloud sign-in guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/cloud-sign-in.html) shows the
use with `Http/Send`.

## Install

```bash
dotnet add package GoldBull.Connections.Azure
```
