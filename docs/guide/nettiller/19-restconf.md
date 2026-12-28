# NetTiller — RESTCONF

## 19. RESTCONF

RESTCONF (RFC 8040) reads and changes the YANG-modelled data of a network device over HTTPS. The package
`GoldBull.NetTiller.Protocol.RestConf` adds it to a credential domain beside a command-line protocol, or alone for a device
that has no command line. This chapter takes you from the registration to a governed write, and ends with what the package
does not do.

RESTCONF uses the endpoint model of `NetTiller.Core`. The samples below need no opt-in; the few parts of the model that
stay experimental are listed in [section 4.6](04e-sessions-leases-and-filters.md#endpoint-leases).
Every C# sample of this chapter is a test (`RestConfGuideSamplesTests`, run against a stand-in server on the loopback address
or a real TLS listener) and is the text of that test unchanged, which `RestConfGuideChapterTests` checks block by block. The
JSON options block and the `openssl` commands are not samples: no test reads or runs them. The samples assume
the namespace `GoldBull.NetTiller.Protocol.RestConf`, the namespaces of `NetTiller.Core` that the types come from
(`GoldBull.NetTiller.Core` and its `Endpoints`, `Governance`, `Drivers`, `Operations` and `Exceptions` namespaces) and the
namespaces of the Microsoft extension packages.

### 19.1 The package

- **Dependencies.** `NetTiller.Core` only, and no third-party package. HTTP is `SocketsHttpHandler` of the runtime; the JSON
  and XML codecs are those of the runtime with fixed limits.
- **Native AOT.** The package claims `IsAotCompatible`, and the claim is measured: the native AOT smoke host runs a JSON and an
  XML read, a PUT and a read of a missing resource through the real client over an in-memory handler. The TLS and socket
  handler and the check of the server certificate are analysed by the native publish and raise no warning, but they were
  run as managed code only (against a Kestrel listener), not natively.
- **Workflow and Durable Task.** The steps `RestConf/Get`, `Put`, `Patch`, `Post`, `Delete` and `GetCapabilities` are in
  [the step catalogue](11a-registration-and-step-catalogue.md#112-step-catalogue), and their twins in
  [the activity catalogue](durable-task/activities.md#activity-catalogue). They call the same client, so everything below
  about governance, redaction and errors holds for them too.
- **Specifications.** RFC 8040 (RESTCONF), RFC 8072 (YANG Patch), RFC 8527 (datastores), RFC 8525 and RFC 7895 (the YANG
  library), RFC 7951 (JSON encoding of YANG data), RFC 6415 (host-meta), RFC 7617 and RFC 6750 (basic and bearer
  authentication).

### 19.2 Registration and options

`UseRestConfProtocol` adds RESTCONF to a credential domain as an **endpoint protocol**: it is offered beside the session
protocol of the domain and selects none. It records itself on the management-capability seam with the key `restconf`, and
registers one `IRestConfClient` for the domain, keyed like the other clients of the domain.

<!-- sample:register-code -->
```csharp
private static ServiceProvider RegisterWithCode()
{
    ServiceCollection services = new();
    _ = services.AddNetTiller(options =>
        {
            options.DeviceType = "endpoint_only"; // a device that has no command line
            options.Username = "netops";
            options.Password = "secret:vault:network/core-routers"; // a reference that a decoder of the host turns into the password
        })
        .UseRestConfProtocol(options =>
        {
            options.RootPath = "/restconf"; // leave it out to discover the root at /.well-known/host-meta
            options.RequestTimeout = TimeSpan.FromSeconds(20);
            options.PreferredEncoding = RestConfEncoding.Json;
        });
    return services.BuildServiceProvider();
}
```

- **A device type is needed.** A call fails with `DeviceUnsupportedException` ("The device type is not configured") unless
  `NetTillerOptions.DeviceType` or `DeviceTarget.DeviceType` names one. `endpoint_only`, built into Core, is the type of a
  device that has no shell: every call over a session protocol fails on it before anything connects, while RESTCONF
  works ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).
- **Order.** Selecting a session protocol removes the secrets contributors of the domain. Call the verb of the session
  protocol first and `UseRestConfProtocol` after it, or call `UseRestConfProtocol` again after it. A second call adds
  nothing and runs both option callbacks in order.
- **The secret of the domain** is a reference such as `secret:vault:network/core-routers` that a decoder of the host turns into
  the password when a connection is resolved ([secret references](01-standalone-use.md#secret-references)).
- **Configuration.** The options also bind from a section. The options of a domain are named after its service key and are
  read each time they are used, so a change of the configuration applies without a restart.

<!-- sample:register-configuration -->
```csharp
private static ServiceProvider RegisterFromConfiguration(IConfiguration configuration)
{
    ServiceCollection services = new();
    _ = services.AddSingleton(configuration);
    _ = services.AddNetTiller("NetTiller")
        .UseRestConfProtocol("NetTiller:RestConf", validateOptionsOnStart: true);
    return services.BuildServiceProvider();
}
```

```json
{
  "NetTiller": {
    "DeviceType": "endpoint_only",
    "RestConf": {
      "RootPath": "/restconf",
      "Tls": { "TrustMode": "PinnedOnly", "ServerCertificatePins": [ "B8a5nKOzCNSvjketXW/P50thx296wSpBRupy/33PqrU=" ] },
      "ReadOnlyOperations": [ "example-ops:get-status" ]
    }
  }
}
```

`UpdateRestConfProtocol(configure)` changes the options of a domain that already has the protocol, and fails the start of the
host when it has not. The capacity and the lease group are changed with `UpdateEndpointProtocol` of the core,
which is experimental (`GBNP0003`)
([section 19.7](#197-leases-and-capacity)).

Options are validated when they are first read, or when the host starts if `validateOptionsOnStart` is `true`. Every problem is
reported at once, with the name of the option and never its value.

| Option | Default | Range and meaning |
|---|---|---|
| `RootPath` | `null`: the root is discovered | `null`, or an absolute path that starts with one `/`, such as `/restconf`. No scheme, host, query, fragment, dot segment, percent sign, backslash, space or control character. |
| `RequestTimeout` | 30 seconds | More than zero and at most one hour. The one time limit of a request; it covers reading the body. |
| `MaxResponseBytes` | 8 MiB (8,388,608) | 1 to 64 MiB (67,108,864). An answer over it fails the call; see [section 19.5](#195-the-requests). |
| `PreferredEncoding` | `Json` | `Json` or `Xml`: the encoding of a request that names none (and the one that `Accept` lists first). |
| `UseProxy` | `false` | `true` uses the proxy of the system. Only HTTPS is sent, so the proxy tunnels with CONNECT and sees the host and port, never the `Authorization` header. TLS stays end to end, so the trust checks of [section 19.3](#193-tls-trust-modes-and-pins) still apply, but on HTTP/1.1 the client then offers no ALPN, so a server that requires it closes the connection. |
| `AllowHttp2` | `false` | `false` speaks HTTP/1.1 only. `true` asks for HTTP/2, and a device that offers only HTTP/1.1 is still reached. |
| `AuthenticationMode` | `Auto` | `Auto`, `Certificate`, `Bearer` or `Basic`; see [section 19.4](#194-authentication). |
| `ReadOnlyOperations` | empty | Names of the form `module:operation` that a caller may declare read-only; see [section 19.5](#195-the-requests). |
| `DetectionModules` | empty (the package ships no row) | Module name to device type; the device type is lower-case letters, digits and underscores and starts with a letter; see [section 19.9](#199-device-types-hints-and-detection). |
| `Tls.TrustMode` | `System` | `System`, `PinnedOnly` or `SystemAndPinned`. |
| `Tls.ServerCertificatePins` | empty | Empty with `System`, at least one with the other two modes. Each pin is the canonical base64 text of 32 bytes. |
| `Tls.AllowUntrustedServerCertificate` | `false` | Allowed with `System` only. |
| `Tls.CheckRevocation` | `true` | A status that cannot be learned refuses the server; see [section 19.3](#193-tls-trust-modes-and-pins). Not used for a pin on the server certificate. |

A call reaches the host of its `DeviceTarget`, on the port of the target, else the port that the platform of the device states
([section 19.9](#199-device-types-hints-and-detection)), else 443. A host that is not a host name or an address is refused before
anything is sent.

### 19.3 TLS, trust modes and pins

RESTCONF is HTTPS only; there is no clear-text mode. The client speaks TLS 1.2 and TLS 1.3 and no older version, follows no
redirect, downloads no certificate while it builds a chain, and keeps no cookie. The trust mode says who judges the
certificate of the server:

| `TrustMode` | The server is trusted when |
|---|---|
| `System` (default) | The platform validates the chain to a trusted root, the validity period, revocation and the host name. A server that nothing vouches for, such as a self-signed one, fails closed. |
| `PinnedOnly` | A pin matches. The trust store of the platform is not asked. |
| `SystemAndPinned` | The platform validation succeeds **and** a pin matches. |

A pin is the SHA-256 of the **subject public key info** of a certificate, in base64: the key and not the certificate, so a
renewed certificate with the same key keeps its pin.

- **A pin on the certificate of the server** identifies its key. Its host name and its validity period are not judged,
  because the handshake proved that the server holds the key.
- **A pin on an issuer** needs that certificate to be at hand, sent by the server or held in a certificate store of the
  system, and a verified path from the certificate of the server to it (signatures, validity periods, basic constraints and
  the server-authentication usage), and then the server certificate must name the host of the device. A .NET server on Linux
  never sends its self-signed root, and many servers leave their root out, so a pin on a root works against them only where
  the root is installed. **Pin an intermediate, or the server certificate itself.**
- **A pinned issuer is trusted until you remove its pin.** `CheckRevocation` checks the certificate of the server, but it
  cannot be relied on to notice that the pinned authority itself was revoked. Remove the pin when the authority is
  compromised.
- **The host name** has to be in the subject alternative names of the certificate, as a DNS name or an IP address. A name in
  the Common Name of the subject only is refused. Only a pin on the server certificate skips the name.
- **`CheckRevocation`** is on by default (RFC 7589 section 5, RFC 5280 section 6.1.3). A revoked certificate is refused, and
  so is one whose status cannot be learned: it names no revocation list and no responder, or the one that it names does not
  answer within 10 seconds. The client asks those addresses over the network of the process, so it has to reach them. A pin
  on the server certificate itself needs no check.
- **A private authority** has to publish revocation lists or run a responder, and name them in the certificates that it
  issues, its intermediates included; many lab and appliance authorities do neither, and their servers are then refused.
  Under a pin on an issuer the client can check only when it has the root as well: sent by the server, or in the certificate
  store of the system. Without it the server is refused. For such a device pin the server certificate itself, or set
  `CheckRevocation` to `false` and keep revocation by other means.
- **`AllowUntrustedServerCertificate`** accepts any certificate, and the credential of the call goes to whoever answers. It
  is allowed with `System` only (a pin that nothing reads, or a mode with nothing to compare with, would look like a
  protection that is not there), it is off by default, and each connection logs warning 7202 with the endpoint. RFC 8040
  section 2.3 asks a client to validate the certificate or to match a pinned one, so this switch is for a lab.
- A server that is not trusted fails the call with `DeviceHostKeyException` ("Server identity not trusted."), the device
  state is untouched, and the message holds no part of the certificate.

To compute a pin, hash the DER form of the subject public key info. With OpenSSL, for a certificate in a PEM file:

```bash
openssl x509 -in server.pem -pubkey -noout \
  | openssl pkey -pubin -outform der \
  | openssl dgst -sha256 -binary \
  | openssl base64 -A
```

and to read it from a device that you can reach (the device sends the certificate that it will present; to pin an intermediate,
save that certificate from `openssl s_client -showcerts` and run the command above on it):

```bash
openssl s_client -connect device.example:443 -servername device.example </dev/null 2>/dev/null \
  | openssl x509 -pubkey -noout \
  | openssl pkey -pubin -outform der \
  | openssl dgst -sha256 -binary \
  | openssl base64 -A
```

Both commands print one line of the form `B8a5nKOzCNSvjketXW/P50thx296wSpBRupy/33PqrU=` (an example value; the certificate
of your server gives its own), which is the value that the code below computes for the same certificate. In code:

<!-- sample:pin-code -->
```csharp
private static string PinOf(X509Certificate2 certificate) =>
    Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
```

and in the options:

<!-- sample:pin-options -->
```csharp
private static void TrustOnlyThisKey(RestConfOptions options, string pin)
{
    options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
    options.Tls.ServerCertificatePins.Add(pin);
}
```

Take the pin from a path that you trust (the console of the device, or your certificate authority). A pin read from a network
that an attacker can reach pins the attacker.

### 19.4 Authentication

`AuthenticationMode` picks which credential of the call authenticates its requests, and the credentials are those of the
`DeviceTarget`, of a credential provider or of the options of the domain
([section 1.3](01-standalone-use.md#13-using-the-client)). The domain options hold only a user name and a password; a token and
a client certificate come from the target or a credential provider.

| Mode | Credential | Sent as |
|---|---|---|
| `Auto` (default) | The first the credentials hold, in this order: a client certificate, a token, a user name with a password | the scheme of the one it found |
| `Certificate` | `ClientCertificatePem` and `ClientCertificateKeyPem` (one PEM text may hold both; the rest of a chain is sent with the first certificate) | the client certificate of the TLS handshake |
| `Bearer` | `Token`, printable ASCII without a space or a line break | `Authorization: Bearer <token>` (RFC 6750) |
| `Basic` | `Username` and `Password`, without a control character and the user name without a colon | `Authorization: Basic <base64 of user:password>` (RFC 7617) |

<!-- sample:authentication -->
```csharp
private static (DeviceTarget Basic, DeviceTarget Bearer, DeviceTarget Certificate) Targets(string host, string certificatePem, string keyPem) =>
(
    new DeviceTarget(host) { Credentials = new DeviceCredentials("netops", "the password") },
    new DeviceTarget(host) { Credentials = new DeviceCredentials { Token = "the-token" } },
    new DeviceTarget(host) { Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem } }
);
```

- A call whose credentials hold no secret of the mode, or one that cannot be sent as the scheme needs, fails with
  `DeviceAuthenticationException` **before the device is connected**. The message is fixed and holds no part of a secret.
- The `Authorization` header is set on each request and is never part of the address. The client follows no redirect, so
  the credential cannot be taken to another address.
- On Linux and macOS the client writes the key of a client certificate to no file of its own. On Windows, whose TLS stack
  cannot use a key that is only in memory, the client loads the certificate again, and its key sits in a key file of the
  user that runs the process for as long as the client keeps the connection. The file is removed when the client disposes
  the certificate; a process that ends without that, by a crash or a kill, can leave it behind.
- On Windows the handshake can also add the intermediate certificates of the PEM text to the `CA` certificate store of the
  machine, or of the user, where they stay. They hold public data only.
- The password, the token, the PEM texts and the base64 form of the basic pair are masked in failure texts, logs and
  transcripts ([section 9](09-security-model.md#9-security-model)). A connection of the client is shared only by calls with
  the same credentials.

### 19.5 The requests

Every call is an `IRestConfClient` method that takes a `DeviceTarget` (or, for a held lease, a `DeviceEndpointLease`) and a
`RestConfRequest`. The request has no member for a credential.

- **`Path`** is the resource below the data resource of the root, in the form of RFC 8040 section 3.5.3 and **already
  percent-encoded**: `ex:interfaces/interface=ge-0%2F0`. Empty is the datastore itself. A path with a query, a fragment, a
  dot segment or a control character is refused with `ArgumentException` before anything is sent. Build it with
  `RestConfResourcePath`, which names a module only where it differs from the parent, encodes each key value once, and
  allows at most 256 characters in a segment and 2,048 in a path.

<!-- sample:path -->
```csharp
private static string InterfacePath(string name) =>
    RestConfResourcePath.Root.Child("ex:interfaces").Entry("interface", name).Value;
```

- **`Encoding`** is `Json` or `Xml`. A request that names none takes the `encoding` that the platform of the device states
  ([section 19.9](#199-device-types-hints-and-detection)), else `PreferredEncoding`. A body has an encoding of its own, and it
  has to equal the one of the request when both are given. `Accept` lists both encodings with the one of the request first;
  the answer is judged by its `Content-Type`.

<!-- sample:xml -->
```csharp
private static async Task<string> ReadAsXml(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfResponse response = await client.GetAsync(
        target,
        new RestConfRequest { Path = "ex:interfaces", Encoding = RestConfEncoding.Xml },
        cancellationToken);

    return response.Payload!.Content; // response.Payload.Encoding says which encoding the device answered in
}
```

- **`Datastore`** (RFC 8527), for example `ietf-datastores:operational`, reads or writes below `ds/<datastore>` instead of
  `data`. The device has to list the datastore in its YANG library; if it does not, the call fails with
  `DeviceUnsupportedException` before the data is requested.

<!-- sample:datastore -->
```csharp
private static async Task<RestConfResponse> ReadOperationalState(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
    await client.GetAsync(
        target,
        new RestConfRequest { Path = "ex:interfaces", Datastore = "ietf-datastores:operational" },
        cancellationToken);
```

- **`IfMatch`** and **`IfUnmodifiedSince`** are the preconditions of RFC 9110. `IfMatch` takes a strong entity tag without
  the `W/` prefix and without control characters (a weak tag never matches under a strong comparison, so it is refused up
  front). A device that refuses the precondition answers 412.
- **`Query`** has the parameters of RFC 8040 section 4.8: `Content`, `Depth` (1 to 65,535), `Fields` (the expression of section
  4.8.3, at most 1,024 characters), `WithDefaults` for a read, and `Insert` and `Point` for a POST or a PUT into an ordered
  list. A parameter that the method does not take, a value that is not valid, or a `point` without `before` or `after`
  (or the reverse) is refused with `ArgumentException`. The server checks the parameters it supports.

#### Reading

A `GET` returns the document, the entity tag and the time of the last change. A `200` has a payload and a `204` has none; a
`404` is an answer with `Found` false, not a failure. The body is read whole or the call fails: structured data is never
cut, so `Truncated` of the response is always false, and an answer over `MaxResponseBytes` fails with
`DeviceOutputLimitExceededException`.

<!-- sample:get -->
```csharp
private static async Task<RestConfResponse> ReadInterfaces(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfResponse response = await client.GetAsync(
        target,
        new RestConfRequest
        {
            Path = "ex:interfaces",
            Encoding = RestConfEncoding.Json,
            Query = new RestConfQuery { Content = RestConfContent.Config, Depth = 3, WithDefaults = RestConfDefaultsMode.Trim },
        },
        cancellationToken);

    // response.StatusCode is 200, response.ETag the entity tag, response.Payload!.Content the document.
    return response;
}
```

<!-- sample:get-missing -->
```csharp
private static async Task<bool> InterfaceExists(IRestConfClient client, DeviceTarget target, string name, CancellationToken cancellationToken)
{
    RestConfResponse response = await client.GetAsync(target, new RestConfRequest { Path = InterfacePath(name) }, cancellationToken);
    return response.Found; // a 404 is an answer, not a failure
}
```

#### Writing

Every write is sent **once**: the client never repeats a write, and a failure after the request was sent leaves the state of
the device unknown (see [section 19.10](#1910-errors)). Every `2xx` status is a success, whichever it is; the body of one that
cannot be read is left out, because the change is made.

| Method | Verb | Does | Success |
|---|---|---|---|
| `PutAsync` | `PUT` | Creates or replaces a data resource. The body is required (RFC 8040 section 4.5). | 201 created, 204 replaced |
| `PatchAsync` | `PATCH` | Merges the body into an **existing** resource; it does not delete and does not create (section 4.6.1). | 200 with a body, or 204 |
| `PostAsync` | `POST` | Creates a child of the resource (section 4.4.1). `Location` names the new resource; it is returned as text and never followed. | 201 |
| `DeleteAsync` | `DELETE` | Removes a data resource (section 4.7). The datastore itself cannot be deleted. | 204 |
| `PatchEditsAsync` | `PATCH` | A YANG Patch, below. | 2xx with a status |
| `InvokeOperationAsync` | `POST` | An operation, below. | 200 with output, or 204 |

<!-- sample:put -->
```csharp
private static async Task<RestConfResponse> ReplaceInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    string path = InterfacePath("eth0");
    RestConfResponse current = await client.GetAsync(target, new RestConfRequest { Path = path }, cancellationToken);

    // IfMatch makes the device refuse the write (412) when the resource changed since it was read.
    return await client.PutAsync(
        target,
        new RestConfRequest
        {
            Path = path,
            IfMatch = current.ETag,
            Body = new RestConfPayload
            {
                Encoding = RestConfEncoding.Json,
                Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""",
            },
        },
        cancellationToken);
}
```

<!-- sample:patch -->
```csharp
private static Task<RestConfResponse> SetMtu(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
    client.PatchAsync(
        target,
        new RestConfRequest
        {
            Path = InterfacePath("eth0"),
            Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":1400}]}""" },
        },
        cancellationToken);
```

<!-- sample:post -->
```csharp
private static async Task<string?> CreateInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfResponse created = await client.PostAsync(
        target,
        new RestConfRequest
        {
            Path = "ex:interfaces",
            Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth2","mtu":1500}]}""" },
        },
        cancellationToken);

    return created.Location; // the address of the new resource, as text; the client never follows it
}
```

<!-- sample:delete -->
```csharp
private static Task<RestConfResponse> RemoveInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
    client.DeleteAsync(target, new RestConfRequest { Path = InterfacePath("eth1") }, cancellationToken);
```

#### YANG Patch

`PatchEditsAsync` sends a YANG Patch (RFC 8072) in one request: from 1 to 64 edits with unique identifiers, applied by the device
in order. Each edit has an `EditId`, an operation (`Create`, `Delete`, `Insert`, `Merge`, `Move`, `Replace` or `Remove`), a
`Target` relative to the resource of the request (`/` is the resource itself), and a `Value` for `Create`, `Insert`, `Merge` and
`Replace`. `Insert` and `Move` take `Where` (`First`, `Last`, `Before`, `After`) and, for the last two, a `Point`. The patch
identifier defaults to `patch`; `PatchId` and `Comment` set your own.

<!-- sample:yang-patch -->
```csharp
private static Task<RestConfResponse> ApplyPatch(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
    client.PatchEditsAsync(
        target,
        new RestConfRequest
        {
            Path = "ex:interfaces",
            PatchId = "mtu-and-cleanup",
            Comment = "Raise the MTU of eth0 and drop eth1",
            Edits =
            [
                new RestConfEdit
                {
                    EditId = "mtu",
                    Operation = RestConfEditOperation.Merge,
                    Target = "/interface=eth0",
                    Value = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" },
                },
                new RestConfEdit { EditId = "drop", Operation = RestConfEditOperation.Remove, Target = "/interface=eth1" },
            ],
        },
        cancellationToken);
```

The specification says that a server applies a patch **all or none**, and the client relies on it: a refused patch fails with
`RestConfPatchException`, whose `EditStatuses` say which edit failed and with which error tags, and a `4xx` refusal reports that the
device is untouched. There is no partial state to read back. A status that says more than a refused patch (a busy device, a
`5xx`) fails as that failure instead. A `2xx` answer whose status cannot be read counts as applied, and `EditStatuses` is empty.

<!-- sample:yang-patch-refused -->
```csharp
private static async Task<IReadOnlyList<RestConfEditStatus>> TryPatch(IRestConfClient client, DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken)
{
    try
    {
        RestConfResponse applied = await client.PatchEditsAsync(target, request, cancellationToken);
        return applied.EditStatuses; // what the device reported for each edit; empty when it reported none
    }
    catch (RestConfPatchException refused)
    {
        // All or none (RFC 8072 section 3): nothing was applied. EditStatuses says which edit the device refused, and why.
        return refused.EditStatuses;
    }
}
```

#### Operations

`InvokeOperationAsync` calls an RPC of the device with `POST` on `operations/<module>:<name>`. `Path` is
`module:operation`, and the body is the input **as the specification wraps it**: `module:input` in JSON, `input` in XML. A
call without a body sends none, and a body that is not the input node is refused with `ArgumentException`. The output, when the
operation has one, is the payload of the response; an output that cannot be read fails the call, with the state of the device
unknown, because the operation ran.

An operation is judged as a **write** and asked about at the write gate, because the specification cannot say that an
operation changes nothing. A host that knows an operation only reads can say so in two steps: it lists the name in
`RestConfOptions.ReadOnlyOperations`, and the caller sets `AccessHint = DeviceOperationAccess.Read`. The call is then judged
as a read. Either alone leaves it a write.

<!-- sample:operation -->
```csharp
private static async Task<RestConfResponse> RunOperations(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    // An operation is judged as a write unless the host lists it as read-only and the call says so.
    RestConfResponse status = await client.InvokeOperationAsync(
        target,
        new RestConfRequest { Path = "example-ops:get-status", AccessHint = DeviceOperationAccess.Read },
        cancellationToken);

    _ = await client.InvokeOperationAsync(
        target,
        new RestConfRequest { Path = "example-ops:reboot", Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"example-ops:input":{"delay":5}}""" } },
        cancellationToken);
    return status; // status.Payload!.Content holds the output of the operation, when it has one
}
```

#### Dry run

A request with `DryRun` sends nothing and returns the plan: `StatusCode` is 0 and `PlannedText` holds the method, the path with
the datastore, the encoding, the `insert` and `point` parameters, the edits, and the body after redaction. The text is cut at
4,096 characters with a line `(truncated)`. The policy, the approval hook and the write gate are still asked about the
intent of the call, and the audit records the call as a dry run.

<!-- sample:dry-run -->
```csharp
private static async Task<string?> Plan(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfResponse plan = await client.PutAsync(
        target,
        new RestConfRequest
        {
            Path = InterfacePath("eth0"),
            Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" },
            DryRun = true,
        },
        cancellationToken);

    return plan.PlannedText; // plan.StatusCode is 0: nothing was sent
}
```

### 19.6 What policy, approval, the write gate and the audit see

A call is a **typed operation** of the device operation runner
([section 4.9](04f-approval-actor-and-write-gate.md#typed-operations)): the context has the kind `Management`, the
protocol `restconf`, the operation name and the access. The client states each operation as follows.

| Operation name | Method | Access | What the policies read |
|---|---|---|---|
| `restconf.get` | `GetAsync` | `Read` | the intent text as the summary |
| `restconf.put`, `restconf.patch`, `restconf.post`, `restconf.delete` | the method of that name | `Write` | one write intent, the intent text |
| `restconf.edits` | `PatchEditsAsync` | `Write` | one write intent **per edit**, all in one request to the gate |
| `restconf.invoke` | `InvokeOperationAsync` | `Write`, or `Read` as described above | the intent `restconf post /operations/<module>:<name>` |
| `restconf.capabilities`, `restconf.detect` | `GetCapabilitiesAsync`, `DetectDeviceTypeAsync` | `Read` | a fixed summary |

Anything that decides on access treats `Unspecified`, and a value it does not know, as a write; RESTCONF always states one.

**The intent text** is one line, `restconf <verb> <target>`, built by `DeviceIntentText`, so that a rule can match it:

- the verb is lower case: `get`, `put`, `patch`, `post` or `delete`;
- the target is `/data/<path>`, `/ds/<datastore>/<path>` or, for an operation, `/operations/<module>:<name>`;
- it holds no query and no value of a body;
- a path is written one way, so that a rule cannot be passed by spelling it differently: an unreserved character is not
  escaped, an escape is in upper case, and a module is named only where it differs from the parent
  (`a:b/c=ge-0%2f0` and `a:b/c=%67%65%2D0` become `/data/a:b/c=ge-0%2F0` and `/data/a:b/c=ge-0`);
- an edit of a YANG Patch has the verb of the method with the same effect: `Create` and `Insert` are `post`, `Merge` is `patch`,
  `Replace` and `Move` are `put`, `Delete` and `Remove` are `delete`; its target is the path of the request followed by the
  target of the edit.

For example `restconf put /data/ex:interfaces/interface=eth0`, `restconf get /ds/ietf-datastores:operational/ex:interfaces` and
`restconf post /operations/example-ops:reboot`.

<!-- sample:governance -->
```csharp
private sealed class Audit : ISessionWriteGate
{
    public List<string> Intents { get; } = [];

    public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
    {
        Intents.AddRange(request.Writes.Select(static write => write.Text));

        // Refuse every delete. The text is "restconf <verb> <target>", the same text that a command policy and an approval hook match.
        return ValueTask.FromResult(request.Writes.Any(static write => write.Text.StartsWith("restconf delete ", StringComparison.Ordinal))
            ? CommandPolicyDecision.Deny()
            : CommandPolicyDecision.Allow());
    }
}
```

The gate is asked once, before a connection is opened, with every intent of the call, so a refusal means that nothing was sent;
a gate that refuses reaches the caller as `DeviceUnsupportedException`. The connection guards (rate limit, circuit breaker,
lockout) are asked for the connection and again for every operation, because RESTCONF keeps no connection state. A refused
authentication (401) counts toward a lockout, and a refused authorization (403) does not
([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)).

**Secret list keys.** The key values of a list whose name the payload redaction lists (`PayloadRedaction:RedactedNames`, which
defaults to names such as `password`, `secret`, `community`, `key` and `api-key`; compared by local name, ignoring case,
hyphens and underscores) are replaced by `********` in what the policies, the approval hooks, the write gates and the audit
read, in the plan of a dry run, in the transcript, and in the texts of the device that a failure keeps. A rule on the path can
therefore match such a list and never its key values. The request that is sent keeps the real value, and the value is also
hidden by its text in the bodies of a dry run and of a recording, as it is written decoded and as it is escaped. A value of
fewer than three characters is not hidden by its text, and a device that writes a value in another form than these two
brings it back.

<!-- sample:secret-lists -->
```csharp
private static void HideTheKeysOfTheseLists(ServiceCollection services) =>
    services.Configure<PayloadRedactionOptions>(options => options.RedactedNames.Add("snmp-user"));
```

### 19.7 Leases and capacity

A call that takes a target claims a slot, connects, runs the one request and gives the slot back. `OpenAsync` takes a
`DeviceEndpointLease` that holds one slot until it is disposed, for a batch of requests (the overloads of each method that take
a lease); it reads the capabilities and the modules of the device into `lease.Info` and puts the path of the root in
`Info.Attributes["restconf-root"]`. A lease of another client or credential domain is refused with `ArgumentException`.

<!-- sample:lease -->
```csharp
private static async Task<int> ReadOverOneLease(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    await using DeviceEndpointLease lease = await client.OpenAsync(target, cancellationToken);
    string root = lease.Info.Attributes["restconf-root"]; // for example /restconf

    RestConfResponse first = await client.GetAsync(lease, new RestConfRequest { Path = InterfacePath("eth0") }, cancellationToken);
    RestConfResponse second = await client.GetAsync(lease, new RestConfRequest { Path = InterfacePath("eth1") }, cancellationToken);
    return root.Length + first.StatusCode + second.StatusCode;
}
```

- **The group is `restconf`**, which is the key of the protocol, so RESTCONF does not share its slots with the command-line
  sessions of a device. The capacity is **4** per device identity by default, and `EndpointPoolOptions.Capacity` changes
  it (`NetTiller:Endpoints:Capacity:restconf` in configuration). A call that finds no free slot waits for
  `SessionAcquireTimeout` and then fails with `DeviceBusyException`
  ([section 4.6](04e-sessions-leases-and-filters.md#endpoint-leases)).
- **Leases are not reused.** The protocol states that every operation is guarded (`GuardEveryOperation`), and a descriptor
  with it refuses `Reuse`. The HTTP connections themselves are pooled by the handler, one handler for each credential,
  and kept for one minute after the last call, so a held lease costs a slot and nothing on the wire.
- **One identity per device.** The identity is `DeviceTarget.DeviceKey`, or `host:port`. Give the RESTCONF and the SSH target
  of one device the same `DeviceKey`, or they count as two devices for slots, circuit breaker and lockout.

<!-- sample:capacity -->
```csharp
private static void TwoSlotsForRestConf(ServiceCollection services) =>
    services.Configure<EndpointPoolOptions>(pools => pools.Capacity[RestConfOptions.PROTOCOL_KEY] = 2);
```

### 19.8 Root discovery, the YANG library and capabilities

- **The root.** With no `RootPath`, the client asks the device for `/.well-known/host-meta` (RFC 6415) with
  `Accept: application/xrd+xml`, takes the one link with the relation `restconf`, and uses its `href` as the root of every
  path. The link is accepted only as an absolute path on the same host and port; a link that names a scheme or another host is
  refused, because later requests carry the credential. A redirect is **not followed** (the specification asks a client to,
  and the package does not, so the credential cannot be taken elsewhere): it fails with a message that tells you to set
  `RootPath`, and the client logs warning 7208. The root is found once for the life of a connection.
- **The library.** `GetCapabilitiesAsync` reads `yang-library-version` at the root, then the `ietf-yang-library:yang-library`
  container (revision 2019-01-04 or later; RFC 8525) or `modules-state` (older, or when the first is absent), and the
  capability URIs under `ietf-restconf-monitoring:restconf-state/capabilities`. It fills `Modules` (name, revision and
  namespace), `Datastores`, `YangLibraryVersion` and `Capabilities`, and the properties `SupportsDepth`, `SupportsFields`,
  `SupportsYangPatch` and `SupportsNmda`. A part that the account may not read, or that the device does not have, is left
  out: the result is empty where nothing was read, and `Truncated` is true when something was left out.
- **Bounds.** At most 4,096 modules, 16 datastores and 512 capabilities; a capability URI is at most 256 characters, a module
  name 256, a revision 32 and a namespace 512. Everything that is kept is bounded, and a device cannot make the client hold
  more.

<!-- sample:capabilities -->
```csharp
private static async Task<bool> OffersYangPatch(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfCapabilities capabilities = await client.GetCapabilitiesAsync(target, cancellationToken);

    // capabilities.Modules lists name, revision and namespace; capabilities.Datastores the datastores of RFC 8527.
    return capabilities.SupportsYangPatch && capabilities.Modules.Any(static module => module.Name == "ex-interfaces");
}
```

### 19.9 Device types, hints and detection

**`endpoint_only`** is the built-in device type of a device with no shell (RESTCONF is its only way in). Policies, audit
entries and telemetry name it. A platform of your own states what its devices need for RESTCONF with an **endpoint hint**, a
platform extension that holds data only: the port that the devices serve it on, and the settings that the package reads. The
package knows one setting, `encoding` (`json` or `xml`). A call takes the port of the hint where its target names none, and
the encoding where its request has none, neither by name nor through a body or the values of its edits; what the call names
wins.

<!-- sample:hint -->
```csharp
private static void StateTheEndpoint(IDriversBuilder drivers) =>
    drivers.AddPlatformExtension(
        "endpoint_only",
        new EndpointHintsExtension
        {
            Hints =
            [
                new EndpointHint
                {
                    Protocol = RestConfOptions.PROTOCOL_KEY,
                    Port = 8443,
                    Settings = new Dictionary<string, string> { ["encoding"] = "xml" },
                },
            ],
        });
```

**Detection.** `DetectDeviceTypeAsync` reads the YANG library and looks up the module names in
`RestConfOptions.DetectionModules`, which maps a module name (compared exactly) to a device type. The device types that match
come back with an accuracy of 99, the most frequent first; a device with no module in the table is `endpoint_only` with an
accuracy of 1, and a device whose library cannot be read has no match (and the client logs warning 7201). A refusal by
governance, a refused authentication and a server certificate that is not trusted are thrown, not reported as no match.

**The table is empty.** The package ships **no row**, because a row needs the YANG library of a real device as its evidence,
and none has been run against the package. To add one, name a module that only that vendor implements:

<!-- sample:detection-row -->
```csharp
private static void DetectVendor(RestConfOptions options) =>
    options.DetectionModules["ex-vendor-system"] = "vendor_os";
```

<!-- sample:detect -->
```csharp
private static async Task<string?> DetectDeviceType(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    DeviceTypeDetectionResult detected = await client.DetectDeviceTypeAsync(target, cancellationToken);
    return detected.BestMatch; // "vendor_os" for a device with the module of the row, "endpoint_only" for one with none, null when the library cannot be read
}
```

### 19.10 Errors

A status that is no success fails the call with the exception of Core that says what it means (RFC 8040 section 7). The status
decides; the `error-tag` only tells apart what one status stands for, and the text of a device is never shown in a message.

| Status | Exception | Failure kind | Retriable | State of the device |
|---|---|---|---|---|
| 401 | `DeviceAuthenticationException` | `AuthenticationFailed` | no; counts toward a lockout | untouched |
| 403 | `DeviceAuthorizationException` | `AuthorizationDenied` | no | untouched |
| 400, 404 (write), 409, 412, 422 | `DeviceConfigException` (`RestConfPatchException` for a YANG Patch) | `ConfigRejected` | no | untouched |
| 400 with `too-big`, 413 | `DeviceOutputLimitExceededException` | `OutputLimitExceeded` | no | untouched for 413, **unknown** for a 400 response that was too big |
| 405, 406, 415, 501 | `DeviceUnsupportedException` | `Unsupported` | no | untouched for a 4xx; unknown for a 501 after a write |
| 409 with only `in-use` and `lock-denied`, 429 | `DeviceBusyException` | `DeviceBusy` | on a read | untouched |
| 503 | `DeviceBusyException` | `DeviceBusy` | on a read | untouched for a read, **unknown** after a write |
| other 5xx | `NetTillerException` | `Unknown` | no | **unknown** |
| 3xx (never followed), a success status that the call does not expect, another 4xx | `DeviceProtocolException` | `ProtocolError` | no | untouched for another 4xx, **unknown** for the others |
| a certificate that is not trusted | `DeviceHostKeyException` | | no | untouched |
| a connection that fails, or a timeout before the connection was ready | `DeviceConnectionException`, `DeviceConnectTimeoutException` | | | untouched |
| a request that times out after it was sent | `DeviceReadTimeoutException` | | on a read | unknown after a write |

- A `4xx` means that the device refused the request, so **nothing was applied**: the exception says so
  (`DeviceStateImpact.None`). That is the reading of the specification for every method (it states atomicity for PATCH and
  YANG Patch, and a failed precondition is not performed); the tags `partial-operation` and `rollback-failed` say that a
  part of the request was carried out and keep the state unknown. A `5xx`, a timeout or a lost connection after the write was
  sent leaves it unknown, and Core retries nothing after a write was sent: read the device before you repeat the call.
- **An operation** is told that nothing ran only for 401, 403, 404, 405 and 415, because an operation can have run before it
  failed with another status.
- The message holds the status, the error tags and the node names of the error paths, never the text of the device.
  `GetRestConfErrors()` returns the errors that the device reported (type, tag, application tag, path and message), with the
  secrets of the call masked and the length bounded, at most eight; read them as data of the device.
- **Checks before the call** throw `ArgumentException` and send nothing: a bad path, a body that is not a well-formed
  document of its encoding within the size and depth limits (no document type declaration; depth at most 64), a weak
  `IfMatch`, a query parameter the method does not take, a lease of another client, or a YANG Patch with no edit, more than 64,
  or edits that share an identifier.

<!-- sample:errors -->
```csharp
private static async Task<string> CreateTwice(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    RestConfRequest create = new()
    {
        Path = "ex:interfaces",
        Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":1500}]}""" },
    };

    try
    {
        _ = await client.PostAsync(target, create, cancellationToken);
        return "created";
    }
    catch (DeviceConfigException refused) when (refused.DeviceStateImpact == DeviceStateImpact.None)
    {
        // A 4xx: the device refused the request, so nothing was applied. The tags are those of RFC 8040 section 7.
        return string.Join(',', refused.GetRestConfErrors().Select(static error => error.Tag));
    }
}
```

**Logs.** The package writes the event ids 7200 to 7299. A message holds an endpoint, a method, a status or the name of a
failure type, and never a path, a header, a body, the text of a device or a credential.

| Id | Level | Meaning |
|---|---|---|
| 7200 | Information | The device offers no YANG library and no capability list |
| 7201 | Warning | The library could not be read, so the device type is unknown |
| 7202 | Warning | Any server certificate is accepted (`AllowUntrustedServerCertificate`) |
| 7203, 7204, 7205 | Debug | A connection opens, opened, failed |
| 7206, 7207 | Debug | A request failed; the server refused it with a status |
| 7208 | Warning | A redirect was answered and is not followed; check `RootPath` |
| 7209 | Warning | An answer was over `MaxResponseBytes` and the rest was dropped |

### 19.11 Transcripts, redaction and replay

When a transcript sink is registered, or `SessionLogDirectory` is set, the runner opens a transcript of the kind `rpc`
(schema `goldbull.nettiller.transcript/2`) for each lease, and the client records each request and each answer of an
operation as one text entry with the operation name (`restconf.get`, `restconf.put`, ...) and a correlation that ties the pair
([section 10.5](10b-tracing-and-transcripts.md#schema-2-sessions-of-typed-messages)).

<!-- sample:transcript -->
```csharp
private static ServiceProvider RecordTranscripts(RestConfLoopbackServer server, DirectoryInfo directory) =>
    Host(server, core: options => options.SessionLogDirectory = directory.FullName);
```

- A request is its method and path, the headers of the closed set that the client sends (`Accept`, `Content-Type`, `If-Match`,
  `If-Unmodified-Since`), an empty line and the body. An answer is `HTTP` and the status, the headers of the closed set that
  it keeps (`Accept-Patch`, `Allow`, `Content-Type`, `ETag`, `Last-Modified`, `Location`), an empty line and the body. The
  query is not recorded, and no header of the credentials is recorded.
- The body passes the payload redactor of the protocol, which masks the leaves whose names `PayloadRedaction:RedactedNames`
  lists, in both encodings, and is then masked once more for the secrets of the call (the credentials, the values of the
  request that the redactor hid, which a device can repeat under another name, and the key values of the secret lists).
- A body that cannot be redacted (it does not parse, it is neither JSON nor XML, it is not UTF-8, or it holds more secrets than
  are searched for) is recorded as `[payload withheld: N bytes]` and never as it came. A recording with a withheld body
  cannot be replayed.
- A request that fails is recorded as an error of its correlation, with the kind of the failure. Connect-time requests
  (host-meta, the read of the root, the description of a lease) belong to no operation and are not recorded. A dry run
  records nothing.

**Replay.** The recording is the format that `ReplayMessageTransport` of the testing package reads
([section 13.18](13-testing-your-app.md#1318-replaying-typed-messages)): in `Strict` mode a request that the recording does not
hold fails with `ReplayMismatchException`, and in `Tolerant` mode it is answered with the only unused exchange of the operation.
The package's own tests record a session over the stand-in server and replay it to the same statuses, entity tags,
times and bodies, with the masked values replayed as the mask. The package has no verb that serves a RESTCONF client from a
recording, and its exchange is internal; replay is a technique of its tests, and a test of yours reaches RESTCONF with a
stand-in server behind the client the way the samples of this chapter do.

### 19.12 Limits

What RESTCONF in this release does not do, and what the chapter does not claim:

- **No locks, no commit, no candidate.** RESTCONF has no lock, no candidate datastore and no commit. Every successful write
  is applied by the device when it answers, and there is nothing to confirm, roll back or save through this protocol.
  A NETCONF lock or a pending confirmed commit on the device can make an edit fail with 409 `in-use`.
- **Atomicity of a plain PATCH is not stated by RFC 8040.** It does not say whether a plain merge that fails halfway leaves
  part of it. RFC 5789, which RFC 8072 cites for the plain merge, requires a server to apply a patch document atomically, and the
  package reports a `4xx` as untouched, but it cannot check either. Use a **YANG Patch** when you need several changes to
  apply together.
- **A YANG Patch applies all or none.** It reports the status of each edit and has no partial state; the package relies on
  the device to apply it atomically (RFC 8072 section 3), and cannot check that it does.
- **PUT, POST and DELETE** are judged untouched after a `4xx` by reading the specification, which does not say it in so many
  words for those methods.
- **No event streams.** Server-sent events (RFC 8040 section 6, `text/event-stream` and the `filter`, `start-time` and
  `stop-time` parameters) are not supported in this release.
- **No `HEAD` and no `OPTIONS`.** The client offers neither; support for YANG Patch is read from the capability list
  instead of `Accept-Patch`.
- **No schema.** The client reads no YANG module. It cannot check canonical forms or that a key is complete, so pass key values
  in the canonical form of their type, and expect the device to reject what is wrong. The loopback server of the tests declares
  its lists by hand for the same reason.
- **A write is never repeated, and the steps add no retry.** A repeat of a `POST` fails on a device that kept the child; see
  [the step catalogue](11a-registration-and-step-catalogue.md#112-step-catalogue) for what is safe to deliver again.
- **The device decides what it serves.** A device can send an error with no `errors` body, a status that the specification
  does not give for the case, or a library with no revision; the client maps by the status first and tolerates what it can.
  The deviations of a particular device are **not documented here**: no device of a vendor has been run against the package
  yet, and a deviation will be written down when a run shows it.
- **Windows and client certificates.** The key of a client certificate is in a user key file while the connection lives
  ([section 19.4](#194-authentication)), so the account of the process needs a place to keep user keys.
- **A redirect is never followed**, root discovery included, and the root pin of [section 19.3](#193-tls-trust-modes-and-pins)
  works only against a server that sends its root.
