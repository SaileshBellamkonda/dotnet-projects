# Workflow connections

A connection is a named set of settings and secret references for one external service. A step asks for it by name and
gets an HTTP client that already authenticates, retries, keeps to the permitted paths and refuses internal addresses.
Workflow input and history carry the name, not the credential.

In this repository the steps [`Http/Send`, `Http/Download`, `Http/Upload`, `Http/GraphQL` and `Http/Soap`](http.md), the
OpsRotaPlus [webhook steps](../opsrotaplus/escalation.md#webhook-connections) and the test step `Connections/Test` read
connections, beside the steps that you write.

## 1. Packages

| Package | Gives |
|---|---|
| `GoldBull.Connections.Abstractions` | The contracts a step library builds on. |
| `GoldBull.Connections` | Definitions from configuration, secrets, the HTTP client, paging, the `http` tester. |
| `GoldBull.Connections.PostgreSQL` | A shared, encrypted store for OAuth2 tokens. |
| `GoldBull.Workflow.Steps.Connections` | The step `Connections/Test` and the workflow `Connections/TestWorkflow`. |

## 2. Declare a connection

```csharp
services.AddConnections(configuration);
```

```json
{
  "ConnectionSecrets": { "FileRoot": "/var/run/secrets/connections" },
  "Connections": {
    "crm": {
      "Type": "http",
      "AllowedSteps": [ "Crm/*", "Connections/Test" ],
      "BaseAddress": "https://crm.example.com/api/",
      "Auth": { "Kind": "Bearer", "Token": "secret:file:crm/token" }
    }
  }
}
```

A name has 1 to 64 ASCII letters, digits, `.`, `_` or `-`. Connections come from configuration only, and only the
workers hold them. **Give every worker of a hub the same connections**: a step runs on any of them.

A setting written as `secret:<scheme>:<reference>` is read from a secret each time it is used; any other value is taken
as it is. A value that starts with `secret:` without that whole form is refused.

| Scheme | The reference is |
|---|---|
| `env` | An environment variable. |
| `config` | A configuration key, which is how a vault that is a configuration provider is used. |
| `file` | A file of at most 64 KiB below `ConnectionSecrets:FileRoot`; one trailing line end is removed. |

`AddSecretResolver<T>` adds a scheme. Prefer references over literal values: a literal secret is as readable as the
configuration that holds it.

### Authentication

| `Auth:Kind` | Settings below `Auth` |
|---|---|
| `ApiKey` | `Key`, and one of `Header` or `QueryParameter` |
| `Basic` | `UserName`, `Password`; one of the two may be empty |
| `Bearer` | `Token` |
| `OAuth2` | `TokenUrl`, `ClientId`, `ClientSecret`, `Scope`; with `RefreshToken` the refresh token grant is used and `ClientSecret` is optional |

Without `Auth:Kind` requests carry no credentials. `AddConnectionAuthenticator<T>` adds a kind.

There is no authorization code or device flow: you supply the first refresh token. The client secret is sent in the
form body only, not as Basic client authentication, and one that starts with `B64:` is Base64-decoded first. A token
without `expires_in` is used for at most one hour. Changing only the client secret does not drop a token that is already
cached. The size of a token response is not limited.

### Other settings

| Setting | Default | Meaning |
|---|---|---|
| `Limits:AllowedMethods` | all but the refused ones | The methods a step may use. |
| `Limits:AllowedPathPrefixes` | the whole base path | Path prefixes below the base path, compared segment by segment. |
| `MaxResponseBytes` | 1 MiB | A larger response fails. |
| `Timeout` | `00:01:40` | One request with its attempts and the waits between them. |
| `Retry:AttemptTimeout` | `00:00:30` | One attempt. |
| `Retry:MaxRetries` | `3` | Sends after the first one, up to 10. |
| `Retry:Delay` | `00:00:01` | The wait before the first retry, doubling after it. |
| `RateLimit:PermitsPerSecond`, `RateLimit:Burst` | none | Counted in one process only, not across workers. |
| `Network:AllowPrivate`, `Network:AllowLoopback` | `false` | Permit private or loopback addresses. |
| `Network:Proxy`, `Network:ProxyUserName`, `Network:ProxyPassword` | none | An [outbound proxy](#proxy). |
| `Network:ProxyEnforcesAddressPolicy` | `false` | Required with a proxy. |
| `TestPath` | empty | What the connection test reads. |

There is no circuit breaker. A bad limit stops the host at start.

## 3. Test a connection

Only a worker has the secrets and the network path, so a test is a step and there is no API route for it.

```csharp
services.AddConnections(configuration);
services.AddWorkflowWorker(builder => builder.AddConnectionSteps().AddConnectionTestWorkflow());
```

Start the workflow `Connections/TestWorkflow` with the input `{"connectionName":"crm"}`, for example with `POST
/workflows`. The `http` tester sends one `GET` to `TestPath`, without retries and without reading the body. The result
holds whether it passed, the class of the status, the time it took and a reason such as `UnknownConnection`,
`StepNotAllowed`, `SecretUnavailable`, `Unauthorized`, `AddressBlocked` or `NoTester`. Another connection type needs an
`IConnectionTester` of its own.

- A connection that lists `AllowedSteps` has to admit `Connections/Test`, also when the steps are registered under a
  service key.
- A type that a step library [guards](#which-steps-may-use-a-connection) has to list `Connections/Test` as well as the
  steps of its owner.
- Whoever may start workflows can then test every connection that admits the test step.

## 4. Use a connection in a step

```csharp
HttpClient client = await connections.GetClientAsync(connectionName, context.StepName, cancellationToken);
Uri address = ConnectionRequestUri.Create(connectionName, client.BaseAddress!, relativePath);
using HttpResponseMessage response = await client.GetAsync(address, cancellationToken);
```

`connections` is `IConnectionHttpClientProvider`, and `context` is the step's `StepRunContext`. Pass `context.StepName`:
it is what `AllowedSteps` is checked against. Build every address with `ConnectionRequestUri.Create`, which refuses an
absolute address, `//host` and dot segments in any encoding, so that workflow input cannot leave the base path. Do not
change the headers of the client: every step shares it. It sends asynchronously only.

`GET`, `HEAD`, `OPTIONS` and a request with an idempotency key are retried after a network failure, a slow attempt, a
rate limit refusal and the statuses 408, 500, 502, 503 and 504. Any other write is sent once, except that it is sent once
more after a 401 when the authenticator has new credentials. `ConnectionRequestOptions` changes this for one request.

**Give a create or send request an idempotency key**, both in `ConnectionRequestOptions` and in the header the service
expects. A retried step runs the request again, so engine retries multiply the retries of the connection.

Separately from `Retry:MaxRetries`, .NET itself can send a request without a body again, up to four sends, when the
connection closes before an answer. With the default retries a read can therefore reach the service 16 times, and the
rate limit does not count those sends.

`IConnectionPager.ReadAllAsync` reads a paged list (offset, page number, cursor, `Link` header or next link) with `GET`
requests that stay within the connection. It stops at 100 pages, 10,000 items or 10 MiB unless the request says
otherwise, and then reports the result as truncated.

## 5. What protects a connection, and what does not

### Which steps may use a connection

`AllowedSteps` lists step names, with `*` for any characters. Names are compared with case, and a step registered under a
service key has the key in its name (`key/Name`). A step library can also **guard** its connection type: then a step
outside that library gets the connection only when `AllowedSteps` names it. The guard exists only on a worker that
registers the library, so give a guarded connection to those workers only, or list `AllowedSteps`. In this repository
the OpsRotaPlus steps guard the type `opsrotaplus-webhook`, the collaboration step libraries guard their own types
(`slack`, `teamsbot`, `teamswebhook`, `github`, `gitlab`, `azuredevops` and `jira`), the RabbitMQ library guards
`rabbitmq`, the [Service Bus library](messaging.md#7-azure-service-bus) guards `servicebus`, the
[Kafka library](messaging.md#8-apache-kafka) guards `kafka`, the
[SQS library](messaging.md#9-amazon-sqs) guards `sqs`, and the
[object storage libraries](object-storage.md#2-connect-to-a-store) guard `s3` and `azure-storage`.

A step of a [published REST connector](rest-connectors.md#grant-a-connection) needs more: a connection that names it in
`AllowedSteps` and states both `Limits:AllowedMethods` and `Limits:AllowedPathPrefixes`.

- **The restriction is per step, not per workflow.** A workflow that takes the connection name from its input lets
  whoever starts it pick any connection that admits the step.
- **It is not a boundary against step code.** A step runs in the worker process and can build a definition or read the
  configuration itself.

### Limits are not authorization

`Limits` check what this client sends. A GraphQL or RPC service carries the operation in the body, a service may read a
path differently, and a vendor SDK does not go through the client at all, so its requests, token requests included, are
outside the address guard too. **Give the connection's identity at the service no more rights than it needs.**

### Addresses

Redirects are not followed and no cookie is stored or sent. Link-local and cloud metadata addresses are always blocked;
private and loopback addresses are blocked unless the connection permits them.

### Proxy

With `Network:Proxy` the proxy resolves the target name, so the client cannot check the address it leads to. Such a
connection is refused at start unless `Network:ProxyEnforcesAddressPolicy` is `true`, which is your statement that the
proxy blocks internal and metadata addresses. The client still refuses blocked address literals, `localhost` and
metadata host names, but behind a proxy the block is only as good as the proxy's rules.

### Secret addresses

A `BaseAddress` that is a `secret:` reference is treated as a credential: the client makes no trace of its requests,
publishes its transport metrics under another meter and removes the transport's message from failures. A connection with
an API key in the query gets no traces either. What this does not cover:

- the host and the port can appear in .NET connection and name resolution telemetry, so do not put a credential in the
  host name;
- the .NET runtime event source still carries the path when someone collects it;
- the request that was sent holds the full address, so **do not log it**;
- items and next links that the pager returns are not redacted.

Before you return or log a text of a service, run it through `IConnectionRedactor`. It replaces the values it knows,
also percent encoded; a value that the service changed in another way is not found, and a very short query value of a
secret address can blank unrelated text.

### History

`[SecretValue]` marks a property in the published schema. **It removes nothing from step input, results or history.**
Keep a secret out of history by passing the name of a connection instead of the value.

## 6. OAuth2 tokens across workers

Without a shared store the tokens, a replaced refresh token included, are in the memory of one process. A service that
replaces the refresh token at each use then allows **one worker only**, and after a restart the configured refresh token
is used again, which such a service refuses: authorise again and set the new token.

```csharp
services.AddNpgsqlDataSource(connectionString);
services.AddPostgreSqlOAuth2TokenStore(options =>
{
	options.Namespace = "billing-production";
	options.EncryptionKey = "secret:file:tokens/key";
});
```

With the store, one worker at a time refreshes a token and all of them see the result. It needs the `connections`
schema ([database setup](../database-setup.md)).

- `Namespace` (1 to 128 characters) keeps the hosts and environments that share a database apart. Workers that share a
  refresh token use the same one.
- The key is 32 random bytes in Base64, given as a secret reference, never as the value. Tokens are encrypted with
  AES-256-GCM and the database never sees the key.
- To change the key, set the old one as `PreviousEncryptionKey` and restart every worker together. A token is written
  with the new key only when it is refreshed, and the host does not start while a row of its namespace decrypts with
  neither key. Before you remove `PreviousEncryptionKey`, delete the rows that were not updated since the change.
- The host does not start when the namespace is empty, a key cannot be used, the database cannot be reached, the schema
  is missing, a row cannot be decrypted or another token store is registered.
- A process that stops after the token endpoint answered and before the token was saved loses a replaced refresh token.
  The connection then needs a new authorisation.
