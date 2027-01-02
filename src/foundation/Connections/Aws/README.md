# GoldBull.Connections.Aws

Adds the authentication kind `AwsSigV4` to the connections of `GoldBull.Connections`. Every attempt of a request is
signed with AWS Signature Version 4 by the signer of the AWS SDK.

```csharp
services.AddConnections(configuration);
services.AddAwsConnectionAuthentication();
```

```json
{
  "Connections": {
    "orders": {
      "Type": "http",
      "BaseAddress": "https://abc123.execute-api.eu-west-1.amazonaws.com/",
      "AllowedSteps": [ "Http/Send" ],
      "Limits": { "AllowedMethods": [ "GET", "POST" ], "AllowedPathPrefixes": [ "prod/orders" ] },
      "Auth": {
        "Kind": "AwsSigV4",
        "Region": "eu-west-1",
        "Service": "execute-api",
        "AccessKeyId": "secret:env:AWS_ACCESS_KEY_ID",
        "SecretAccessKey": "secret:env:AWS_SECRET_ACCESS_KEY"
      }
    }
  }
}
```

## Settings

All keys are below `Auth`.

| Key | Meaning |
|---|---|
| `Region` | required, the signing region |
| `Service` | required, the signing name of the service, such as `execute-api`, `ssm` or `s3` |
| `AccessKeyId`, `SecretAccessKey` | the keys, best as secret references |
| `SessionToken` | the token of temporary keys |
| `UseDefaultCredentials` | `true` to use the default credential chain of the AWS SDK instead of keys |

A connection names keys or `UseDefaultCredentials`, not both. The default chain is read only when it is `true`.

## Behaviour

- The signature covers the method, the address, the body and the headers `Host`, `Content-Type`, `Content-MD5` and
  `x-amz-*`. A caller's `x-amz-content-sha256` is replaced, so a body is never left out.
- The body is signed from memory. A body above the buffer limit of the connection pipeline (4 MiB) is refused.
- A request answered with 401 is signed again and sent once more. Many AWS services answer 403 for a bad or expired
  signature, which is returned as it is.
- No key or signature is in a log line or an exception of this package.
- The default credential chain calls AWS endpoints over the SDK's own network stack. The network settings and the
  outbound address guard of the connection do not apply to those calls.

The [cloud sign-in guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/cloud-sign-in.html) shows the
use with `Http/Send`.

## Install

```bash
dotnet add package GoldBull.Connections.Aws
```
