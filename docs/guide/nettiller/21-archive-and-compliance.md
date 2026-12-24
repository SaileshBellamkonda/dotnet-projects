# NetTiller: Configuration archive

## 21. Configuration archive

The package `GoldBull.NetTiller.Management.Archive` reads the configuration of a network device, redacts it, keeps each
version in a store and reports how the latest version differs from the one before it, or from the configuration you
intend the device to have. The store that ships is a Git repository on the local disk. The archive only reads devices and
never sends a configuration command.

- ⚠️ Redaction is best effort and the history is permanent. Read [section 21.3](#213-keep-the-archive-safe) before the
  first capture.
- ⚠️ The archive is not a restorable backup. The stored text has its secrets masked, its volatile lines left out and its
  trailing white space trimmed, so do not load it back into a device.
- The package has no workflow step, Durable Task activity or scheduler. Your application decides when to capture.

### 21.1 Set up the archive

Install `GoldBull.NetTiller.Management.Archive` beside a protocol package and a driver package, and select a store on
the NetTiller builder. `UseGitArchive` takes the directory of the archive, which has to be an absolute path: a relative
one is refused with an `ArgumentException`, because it would move with the working directory of the host.

```csharp
// The key comes from your secret store: at least 16 bytes.
byte[] hashKey = Convert.FromBase64String(builder.Configuration["Archive:HashKey"]!);

builder.Services
    .AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseGitArchive("/var/lib/nettiller/archive", options => options.HashKey = hashKey);
```

The verb registers the store (`IConfigArchiveStore`), a `ConfigArchiver` and a `ConfigDriftAnalyzer` for the credential
domain of the builder. A keyed domain gets keyed services, so resolve them with its key. When a domain selects a store
twice, the last one wins.

`ConfigArchiveOptions` is set through the delegate of the verb. It is not bound to a configuration section.

| Option | Default | Meaning |
|---|---|---|
| `HashKey` | empty | Key of the hash kept with each version, at least 16 bytes |
| `UncoveredPlatforms` | empty | Secret line patterns of platforms without a built-in rule |
| `MaxTextChars` | 4 MiB characters | Longest configuration that is archived or compared |
| `MaxDriftHunks` | 50 | Most hunks in one drift, 0 for counts only |
| `MaxDriftLines` | 500 | Most hunk lines in one drift, 0 for counts only |

The options are checked when the host starts, or else when they are first read. The archiver and the analyzer read them
once, when they are made.

### 21.2 Capture a configuration

```csharp
INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
ConfigArchiver archiver = provider.GetRequiredService<ConfigArchiver>();

DeviceTarget target = new("10.0.0.1", DeviceType: "cisco_ios", Name: "edge-1", DeviceKey: "cmdb-100");
ConfigArchiveAddResult result = await archiver.CaptureAsync(client, target, ConfigSource.Running, cancellationToken: cancellationToken);

// Added: a new version. Unchanged: the content equals the latest version, and nothing was stored.
Console.WriteLine($"{result.Status} {result.VersionId}");
```

The versions of a device are kept under an archive key: the `archiveKey` argument, else the `DeviceKey` of the target,
else its `Name`. Keys are compared case-sensitively. The host is never used, because an address can move to another
device. Running and startup configurations have separate histories.

A capture stores a new version when the text or the hash differs from the latest one. The hash is taken over the
normalized, unredacted text, so a changed secret makes a new version although the stored text is the same. Volatile lines
take part in neither.

`CaptureAsync` throws `InvalidOperationException` and stores nothing when:

- there is no archive key (the device is then not read);
- the configuration is not redacted, so keep `NetTillerOptions.RedactConfigSecrets` on;
- it is longer than `MaxTextChars`, or empty as read or after normalizing;
- its device type cannot be masked ([section 21.4](#214-platforms)).

A read that the client cannot finish (closed channel, read timeout or output limit) fails in the client, so a partial
configuration is not stored.

### 21.3 Keep the archive safe

🔒 Treat the archive, every copy of it and every report as sensitive.

- **Redaction is best effort.** The built-in rules, your `SecretLinePatterns` and your redaction rules mask what they
  recognize. A secret in a form that none of them knows is stored in clear text. See what is and is not masked in
  [configuration utilities](05-configuration-utilities.md#5-configuration-utilities), and check a captured
  configuration of each platform you run.
- **History is permanent.** A later rule does not change versions that are already stored, and the package has no call
  that removes one. A secret that got in has to be treated as disclosed: change it on the device.
- **Keep the directory private.** On Linux the store creates its root readable by its owner alone. It does not change a
  root that already exists: when group or others have access, it logs warning 13001. On Windows, restrict the directory
  with its access control list.
- **Set `HashKey`.** Without it each version carries a plain SHA-256 of the unredacted text, which lets anyone who reads
  the archive test guesses of a weak secret. The archiver logs warning 13000 once. Keep the key outside the archive and
  keep it stable ([section 21.6](#216-drift) says what a new key does).

### 21.4 Platforms

The built-in redaction rules cover these device types, compared without regard to case:

`cisco_ios`, `cisco_xe`, `cisco_xr`, `cisco_nxos`, `cisco_asa`, `arista_eos`, `juniper`, `juniper_junos`,
`paloalto_panos`, `fortinet`, `huawei`, `huawei_vrp`, `huawei_vrpv8`, `vyos`

The list is exact. The name that the target or the options give is compared, not the driver it resolves to, so another
name for one of these platforms (`cisco_ftd` or `cisco_ioswlc`, for example) is refused.

To archive any other device type, name it in `UncoveredPlatforms` with at least one regular expression for its secret
lines:

```csharp
options.UncoveredPlatforms["mikrotik_routeros"] = [@"password=(?<secret>\S+)"];
```

Naming a platform makes you responsible for its redaction. The patterns mask as `SecretLinePatterns` do (the group
`secret`, otherwise the whole line), on top of whatever the client already masked. They are the only rules written for
that platform, so list every form of secret line it prints and read a captured version before you rely on them. The
line above is an illustration, not a complete set. Blank patterns do not count, and an unusable expression stops the
options check.

### 21.5 The Git store

`GitConfigArchiveStore` needs Git 2.28 or later in a directory of the `PATH`. Below its root it keeps the bare
repository `repository.git`, an empty `home` directory, the lock file `store.lock` and a private index. Each version is
one commit on the branch `main`:

```text
devices/<key>-<hash of the key>/running.cfg    the redacted, normalized text
devices/<key>-<hash of the key>/running.json   key, name, device type, hash, capture time, actor
```

The repository is bare, so clone it to browse the files and their history:

```bash
git clone /var/lib/nettiller/archive/repository.git archive-copy
cd archive-copy
git log --patch -- 'devices/*/running.cfg'
```

The clone holds the whole history, so protect it like the archive. Changes made in it do not reach the store.

⚠️ The store owns `repository.git`. It replaces the `config` of the repository with its own and removes `commondir` and
`config.worktree`, on reads as well as writes. A setting you add there, such as a remote or `gc` options, is lost. To
copy the history elsewhere, pull from a clone or back up the directory.

Other things to know:

- `git` runs without the configuration of the user or the system, without inherited `GIT_` variables and without hooks.
  A `git` process that runs longer than one minute is ended and the call fails with a `TimeoutException`.
- Writers, also in other processes, take turns through `store.lock`, which needs a file system with file locking. A
  write waits while another writer holds the lock, until its cancellation token is cancelled. Any other failure to open
  `store.lock` fails the write.
- The store refuses a `repository.git`, or its `objects`, `refs` or `refs/heads` directory, that is a link.
- The store never runs `git gc`, so the repository grows with loose objects.

### 21.6 Drift

`ConfigDriftAnalyzer` compares what is in the store and reaches no device.

```csharp
ConfigDriftAnalyzer analyzer = provider.GetRequiredService<ConfigDriftAnalyzer>();

// The latest version against the version before it.
ConfigDrift changed = await analyzer.AgainstPreviousAsync("cmdb-100", cancellationToken: cancellationToken);

// The latest version against the intended configuration.
FileIntendedConfigSource intended = new("/etc/nettiller/intended");
ConfigDrift drifted = await analyzer.AgainstIntendedAsync("cmdb-100", intended, cancellationToken: cancellationToken);
```

A `ConfigDrift` holds a status, the version ids, the counts of added and removed lines and the hunks. The baseline is the
old side and the latest version the new side.

| Status | Meaning |
|---|---|
| `NoChange` | The text equals the baseline |
| `Changed` | The redacted text differs |
| `SecretOnlyChange` | Same text as the previous version, other hash |
| `NoBaseline` | No version, no earlier version or no intended configuration |
| `TooLarge` | Too much to compare line by line, or the intended text exceeds `MaxTextChars` |
| `NotComparable` | The intended text cannot be masked, or nothing of it is left after normalizing |

`IsTruncated` says that hunks or lines were left out to stay within `MaxDriftHunks` and `MaxDriftLines`. The counts
cover the whole comparison.

`FileIntendedConfigSource` reads `<device key>.cfg` directly below its root, else `<name>.cfg`. A key or name that is
not a plain file name, such as one with a directory separator, has no file by it. The files are UTF-8, at most 4 MiB
unless the constructor says otherwise. A missing root, an unreadable or too large file, text that is not UTF-8 and a link
that leaves the root throw an exception with a fixed message. Implement `IIntendedConfigSource` to read from elsewhere.

Limits of the comparison:

- An unchanged capture adds no version, so the comparison with the previous version repeats the last change until the
  device changes again. To act on news only, look at the status that `CaptureAsync` returns.
- After a new hash key, the next capture stores a version with equal text, and it reads as `SecretOnlyChange`. A change
  of the key cannot be told from a change of a secret. Plain and keyed hashes are never compared with each other.
- The intended text is masked with the built-in rules, the `SecretLinePatterns` of the domain and the
  `UncoveredPlatforms` patterns. Redaction rules registered with the container (`AddSecretLineRule`,
  `AddStatefulSecretLineRule`) do not apply to it, so such a line can show as a difference and carry the intended value
  into the hunk.
- A masked value equals any other masked value, so an intended secret is not checked.

### 21.7 Reports

`ReportAsync` compares every archived device, with the previous version or with the intended configurations:

```csharp
ConfigDriftReport report = await analyzer.ReportAsync(ConfigSource.Running, intended, cancellationToken);

string json = report.ToJson();         // every member, hunks included
string csv = report.ToCsv();           // one row for each device, no hunks
string markdown = report.ToMarkdown(); // counts, a device table and the changed lines
```

A failure of the store or of the intended source is passed on, and there is then no report: one unreadable intended file
is enough. The CSV has no hunks. Its fields go through `ConfigReportCsv.Field`, which keeps a spreadsheet from running a
value as a formula.

A report holds device names and configuration lines, so it is as sensitive as the archive.

### 21.8 Your own store

`UseArchive(store)` selects your own `IConfigArchiveStore` in place of the Git repository. A store keeps each entry as it
is given and neither redacts nor normalizes it. The XML documentation of the interface states the contract, and
`ConfigArchiveStoreContractScenarios` checks it from any test framework: run every scenario of `All` against a new
`IConfigArchiveStoreContractHarness`.
