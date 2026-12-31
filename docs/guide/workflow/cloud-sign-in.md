# Cloud sign-in and long operations

`Http/Send` calls Azure and AWS APIs through an `http` connection whose authentication kind signs each request. There
are no steps per cloud service: the method, the path and the body come from the workflow.

**A connection that admits `Http/Send` has no allow list beyond its own `Limits`.** Whoever can start a workflow that
picks the connection can call every method and path those limits leave open, with the rights of its identity. So:

- Give the identity only the roles or policies that the workflows need.
- Set `AllowedSteps`, `Limits:AllowedMethods` and `Limits:AllowedPathPrefixes` on every cloud connection.
- Give these connections to dedicated workers only.

See [Workflow connections](connections.md) for how to declare and protect a connection, and
[HTTP requests](http.md) for the step.

## 1. Packages

| Package | Adds |
|---|---|
| `GoldBull.Connections.Azure` | The kind `Azure`: a Microsoft Entra ID bearer token |
| `GoldBull.Connections.Aws` | The kind `AwsSigV4`: AWS Signature Version 4 |
| `GoldBull.Workflow.Steps.Http` | `Http/Send` |
| `GoldBull.Workflow.Steps.Connections` | `Connections/AwaitAzureOperation` |

```csharp
services.AddConnections(configuration);
services.AddAzureConnectionAuthentication();
services.AddAwsConnectionAuthentication();
services.AddWorkflowWorker(builder => builder
    .AddHttpSteps()
    .AddAzureOperationSteps()
    .AddAzureOperationWorkflow());
```

Every attempt of a request gets a token or a signature of its own. After an answer 401 the request is authenticated
again and sent once more.

## 2. Azure

```json
{
  "Connections": {
    "arm": {
      "Type": "http",
      "BaseAddress": "https://management.azure.com/",
      "AllowedSteps": [ "Http/Send", "Connections/GetAzureOperation" ],
      "Limits": {
        "AllowedMethods": [ "GET", "POST" ],
        "AllowedPathPrefixes": [ "subscriptions/11111111-2222-3333-4444-555555555555" ]
      },
      "Auth": {
        "Kind": "Azure",
        "Credential": "ManagedIdentity",
        "Scope": "https://management.azure.com/.default"
      }
    }
  }
}
```

The settings below `Auth`. `Scope` is required with every credential form.

| `Credential` | Required | Optional |
|---|---|---|
| `ManagedIdentity` | | `ClientId` of a user assigned identity; the system assigned one without it |
| `WorkloadIdentity` | | `TenantId`, `ClientId`; else the variables of the workload |
| `ClientCertificate` | `TenantId`, `ClientId`, `Certificate` | `CertificatePassword` |
| `ClientSecret` | `TenantId`, `ClientId`, `ClientSecret` | |

`Certificate` is one PEM text with the certificate and its private key. Give secrets as references, such as
`secret:env:ARM_CLIENT_SECRET`. There is no `DefaultAzureCredential`.

```csharp
IHttpSteps http = context.CreateClient<IHttpSteps>();
HttpResultV1 started = await http.SendV1Async(new HttpSendRequestV1(
    "arm",
    "POST",
    "subscriptions/11111111-2222-3333-4444-555555555555/resourceGroups/app/providers/Microsoft.Compute/virtualMachines/vm1/start",
    Query: new Dictionary<string, string> { ["api-version"] = "2024-07-01" }));
```

## 3. AWS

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

| Key below `Auth` | Meaning |
|---|---|
| `Region` | Required, the signing region. |
| `Service` | Required, the signing name of the service, such as `execute-api`, `ssm` or `s3`. |
| `AccessKeyId`, `SecretAccessKey` | The keys, best as secret references. |
| `SessionToken` | The token of temporary keys. |
| `UseDefaultCredentials` | `true` to use the default credential chain of the AWS SDK instead of keys. |

A connection names keys or `UseDefaultCredentials`, not both. The body is signed from memory, up to 4 MiB; a larger one
is refused. Many AWS services answer 403 for a bad or expired signature, which is returned as it is.

```csharp
HttpResultV1 order = await http.SendV1Async(new HttpSendRequestV1("orders", "GET", "prod/orders/42"));
```

## 4. Wait for an Azure operation

Azure Resource Manager answers a long operation with `202 Accepted` or `201 Created` and a header that says where to
ask. The workflow `Connections/AwaitAzureOperation` waits for it on durable timers, so no step blocks. Pass the headers
of the answer:

```csharp
string? Header(string name) => started.Headers.FirstOrDefault(header => header.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

AwaitAzureOperationResult done = await context.CreateSubWorkflow<AwaitAzureOperationResult>(
    "Connections/AwaitAzureOperation", "V1", instanceId: null, new AwaitAzureOperationInput
    {
        ConnectionName = "arm",
        AzureAsyncOperation = Header("Azure-AsyncOperation"),
        Location = Header("Location"),
        RetryAfterSeconds = int.TryParse(Header("Retry-After"), out int seconds) ? seconds : null,
    });
```

- `Azure-AsyncOperation` is followed when it is set, else `Location`. A `Retry-After` of an answer is honoured.
- The result has the `Status` `Succeeded`, `Failed` or `Canceled` and the `Error` of a failed operation. A failed
  operation is a result, not a failed workflow: check `Status`.
- The workflow fails after `Timeout` (1 hour) or `MaxAttempts` (500, at most 1000) reads. Waits are at least 1 second,
  and the first wait of `RetryAfterSeconds` counts against `Timeout`.
- The connection has to list `Connections/GetAzureOperation` in `AllowedSteps` and set `Limits:AllowedPathPrefixes`.
- A refusal of the connection or of the address is marked as not retriable. An unexpected failure of the step names only
  the step and the type of the exception.
  Without prefixes, or with one that covers the whole base path, the step is refused: it can read any address below
  them, not only operations. Keep them as narrow as the operations allow.
- The `Body` of the last answer is returned only with `IncludeBody = true`, cut at 32 KiB of characters. It is then kept
  in the history of the instance in clear text, with only the secrets of the connection taken out. Keys, connection
  strings and SAS tokens in it stay readable to everyone who can read the instance, for as long as the history is kept.
- An address with another origin than the connection, or outside its base path, is refused without a request.
- The operation address is kept in the history, its query included.

## 5. Poll from your own workflow

`PollUntilAsync` repeats a check until it is done, for any remote operation. Call it from workflow code only.

```csharp
JobState state = await context.PollUntilAsync(
    "import of orders",
    () => jobs.GetStateAsync(jobId),
    state => state.Finished,
    new PollOptions { Interval = TimeSpan.FromSeconds(15), Timeout = TimeSpan.FromMinutes(30) });
```

The wait starts at `Interval` (10 seconds), grows by `Backoff` (2) up to `MaxInterval` (5 minutes), and the call throws
`TimeoutException` with the name you gave after `Timeout` (1 hour) or `MaxAttempts` (500) checks.

## 6. Outside the connection's network rules

Azure.Identity and the default AWS credential chain call their token and metadata endpoints over their own network
stacks. The connection's proxy, limits and outbound address guard do not apply to those calls.
