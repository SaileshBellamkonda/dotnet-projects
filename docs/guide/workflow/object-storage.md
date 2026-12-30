# Object storage with S3 and Azure Blob

A workflow stores, reads, lists and deletes objects, and signs links to them, in Amazon S3, an S3 compatible store or
Azure Blob Storage. Each call names a [connection](connections.md), so a workflow never holds a key.

## 1. Packages

| Package | Steps | Register | Connection type |
|---|---|---|---|
| `GoldBull.Workflow.Steps.S3` | `S3/Put`, `S3/Get`, `S3/List`, `S3/Delete`, `S3/SignedLink` | `AddS3Steps` | `s3` |
| `GoldBull.Workflow.Steps.AzureBlob` | `AzureBlob/Put`, `AzureBlob/Get`, `AzureBlob/List`, `AzureBlob/Delete`, `AzureBlob/SignedLink` | `AddAzureBlobSteps` | `azure-storage` |

Both need the connection services. A host without `AddConnections` fails at start.

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddS3Steps().AddAzureBlobSteps());
```

With a service key the step names start with it, for example `Partner/S3/Put`, and the options carry the key as their
name.

## 2. Connect to a store

Both types are guarded: without `AllowedSteps`, only the steps of the library that owns the type get the connection. A
connection that does list `AllowedSteps` has to admit the steps that use it, such as `S3/*`.
[Which steps may use a connection](connections.md#which-steps-may-use-a-connection) has the rules. Every worker that can
run the steps needs the same connections.

The address guard of connections does not cover the clients of Amazon and Azure, and neither do the `Network` and
`Limits` settings. Nothing in the host limits which address a connection names. Give the identity of the connection only
the rights and the buckets or containers that it needs.

### S3

```json
{
  "Connections": {
    "reports": {
      "Type": "s3",
      "Region": "eu-central-1",
      "Auth": {
        "AccessKeyId": "secret:env:S3_ACCESS_KEY_ID",
        "SecretAccessKey": "secret:env:S3_SECRET_ACCESS_KEY"
      }
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Auth:AccessKeyId`, `Auth:SecretAccessKey` | required | An access key. There is no other way to sign in: no role, instance profile or session token |
| `Region` | none | Required without `ServiceUrl`. With it, the region the requests are signed for, `us-east-1` if left out |
| `ServiceUrl` | Amazon S3 | The address of an S3 compatible store |
| `ForcePathStyle` | `false` | Puts the bucket in the path instead of the host name, which many compatible stores need |
| `ChecksumWhenRequired` | `false` | `true` for a store that refuses the checksums the client sends on its own |

A `ServiceUrl` is a scheme, a host and a port. An address with a path is refused, because the store would read the path as
the bucket or as the start of the key. This also rules out a store that a reverse proxy serves under a sub-path. Give it
a host name or a port of its own.

The tests run against SeaweedFS. Amazon S3 itself and other compatible stores were not tested, so try yours.

### Azure Blob Storage

```json
{
  "Connections": {
    "archive": {
      "Type": "azure-storage",
      "ConnectionString": "secret:env:ARCHIVE_STORAGE_CONNECTION_STRING"
    }
  }
}
```

A connection has exactly one of these:

| Setting | Meaning |
|---|---|
| `ConnectionString` | A connection string with an account key or a shared access signature |
| `AccountUrl` | The `https` address of the account, without a query. The host signs in with a `TokenCredential` |

For `AccountUrl`, register the credential as a keyed service under the name of the connection:

```csharp
builder.Services.AddKeyedSingleton<TokenCredential>("archive", credential);
```

An address may name the account in its path only when its host is an IP address, as `http://127.0.0.1:10000/devaccount`
does, and then the account is the only segment. An address with a host name has no path. An emulator that you reach by a
name, such as `http://azurite:10000/devaccount` in a container network, is therefore refused.

The tests run against Azurite. Azure itself, and a sign-in with a `TokenCredential` against it, were not tested.

### Without TLS

A store or account reached with `http` also needs `AllowPlaintext` on the options of the host. The content then crosses
the network as it is.

```csharp
builder.Services.Configure<S3StepOptions>(options => options.AllowPlaintext = true);
```

### Test a connection

[The connection test](connections.md#3-test-a-connection) works for both types. It lists the buckets of an S3 store, or
the containers of an account. A key that may use its bucket but may not list buckets or containers is reported as
`Unauthorized`, although the steps can work with it. The test reads `AllowPlaintext` from the unkeyed options.

## 3. Allow destinations and folders

Both lists are empty by default, which refuses every call.

```csharp
builder.Services.Configure<S3StepOptions>(options =>
{
    options.AllowedDestinations.Add("reports/2026/*");       // bucket "reports", keys below "2026/"
    options.AllowedDestinations.Add("reports/latest.json"); // one object
    options.AllowedRoots.Add("/var/lib/worker/exchange");
});
```

A destination is `{bucket}/{key}` or `{container}/{key}`. An entry that ends in `*` matches by prefix, any other entry
matches exactly, and both compare with case.

**A list needs an entry that ends in `*`.** It shows every key below its prefix, so an exact entry never allows it. With
the entries above, a list of `reports` with the prefix `2026/` runs and one without a prefix does not.

These names are refused whatever the list says:

- a bucket or container name that is `.` or `..`, or holds `/`;
- a key that starts with `/` or has a `..` segment;
- for Azure, a key with a `.` segment, because the client would reach another blob.

`AllowedRoots` holds the folders of the worker that a put may read and a get may write. Paths are absolute, and a link
that leads out of them is refused.

## 4. The steps

```csharp
IS3Steps store = context.CreateRetryableClient<IS3Steps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

S3PutResultV1 stored = await store.PutV1Async(new S3PutRequestV1(
    "reports",
    Bucket: "reports",
    Key: "2026/summary.json",
    Text: summary,
    ContentType: "application/json")).ConfigureAwait(true);
```

The Azure steps have the same shape, with `IAzureBlobSteps` and `Container` in place of `Bucket`.

### Put

A put takes exactly one of `Text`, `ContentBase64` and `LocalPath`, and returns the size and the SHA-256 of the content.

With `Overwrite` false, the default, an existing object is not replaced. The step succeeds when the object already holds
the same content, so a retried put does not fail, and fails when it holds other content. To know the content, a put keeps
its digest as metadata: `goldbull-sha256` on S3 and `goldbull_sha256` on Azure, whose metadata names allow no `-`. An
object that another writer stored has no digest and counts as other content. A compatible store that ignores conditional
writes replaces the object whatever `Overwrite` says.

> [!WARNING]
> Do not change a file while a step uploads it. The digest is taken before the content is sent, so a file that changes in
> between can be stored with the digest of its earlier content. A later put of the earlier content then succeeds without
> storing anything.

### Get

A get returns the content in the result, as UTF-8 text or with `AsBase64`, or writes it to `DestinationPath`. A file
appears complete or not at all.

With `Overwrite` false a get fails when the file exists. That includes a repeat of a step that wrote the file and was then
run again, so use a file name that is new for each instance, or set `Overwrite`.

### List

A list returns at most `MaxListEntries` entries with `Truncated` and a `ContinuationToken`. Call it again with the token
while `Truncated` is true. Azure can return fewer entries than asked for and still have more.

### Delete

Deleting an object that is not there succeeds. A bucket or container that is not there is a failure. Azure refuses to
delete a blob that has snapshots, and the step fails.

### Signed link

A signed link lets its holder read one object without a key, until it expires.

```csharp
S3SignedLinkResultV1 link = await store.SignedLinkV1Async(
    new S3SignedLinkRequestV1("reports", "reports", "2026/summary.json", LifetimeSeconds: 600)).ConfigureAwait(true);
```

> [!CAUTION]
> A signed link is a secret, and it is kept in the workflow history in clear. The result marks `Url` as a secret value,
> but the mark [redacts nothing](connections.md#history). Everyone who can read the history can use the link while it
> works. Keep lifetimes short.

A link that an account key or an access key signed cannot be withdrawn by itself. It works until it expires, or until you
change that key.

A link that writes is off until you set `AllowWriteLinks`. It replaces an existing object, whatever `Overwrite` rules the
put step follows, and the size limits of the steps do not apply to what is uploaded through it. An upload to Blob Storage
has to send the header `x-ms-blob-type: BlockBlob`:

```bash
curl -X PUT -H "x-ms-blob-type: BlockBlob" --data-binary @report.json "$LINK"
```

An Azure connection signs with the account key of its connection string, or, with `AccountUrl`, with a user delegation
key, for which its identity needs permission at the account. A connection string that holds only a shared access signature
cannot sign links.

## 5. Limits

The same properties exist on `S3StepOptions` and `AzureBlobStepOptions`.

| Option | Default | Meaning |
|---|---|---|
| `MaxInlineBytes` | 65,536 | The largest content in a request or a result. Inline content is kept in the history |
| `MaxFileBytes` | 1 GiB | The largest file a step uploads or downloads |
| `MaxListEntries` | 1,000 | The most entries of one list; at most 1,000 |
| `DefaultLinkLifetime` | 15 minutes | The lifetime of a link when the request names none |
| `MaxLinkLifetime` | 1 hour | The longest lifetime; at most 7 days |
| `AllowWriteLinks` | `false` | Whether links that write can be signed |
| `AllowPlaintext` | `false` | Whether a store may be reached without TLS |

An S3 put sends the object in one request, which Amazon S3 limits to 5 GiB, so a larger `MaxFileBytes` does not help
there.

## 6. Failures and metrics

A step that is refused or that the store refuses throws `StepFailureException`. The message has the keys of the connection
taken out. The `GoldBull.Workflow.Infrastructure` meter counts `step.s3.runs`, `step.s3.failures`, `step.azureblob.runs`
and `step.azureblob.failures`, each with the tag `step.name`.
