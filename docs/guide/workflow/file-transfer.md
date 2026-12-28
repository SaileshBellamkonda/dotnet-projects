# Transferring files with SFTP and FTPS

The SFTP and FTP steps upload, download, list, move and delete files on a remote server. SFTP runs over SSH. FTPS is FTP
over TLS. They are different protocols, so pick the library that matches what the server speaks.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.Ssh` | `ISftpSteps`, and `ISshSteps` for [commands](step-libraries.md#6-ssh) | `AddSshSteps` |
| `GoldBull.Workflow.Steps.Ftp` | `IFtpSteps` and the tester of the connection type `ftp` | `AddFtpSteps` |
| `GoldBull.Connections` | [Connections](connections.md), which the FTP steps need | `AddConnections` |

The two libraries are set up differently. The SFTP steps take the server and the sign-in from `SshOptions` of the
worker. An FTP step names a [connection](connections.md) in its request.

**Give every worker of a hub the same registrations, settings, connections and files.** A step runs on any of them.

## 2. Set up SFTP

```csharp
builder.Services.Configure<SshOptions>(options =>
{
    options.Host = "sftp.example.com";
    options.Username = "transfer";
    options.PrivateKeyPath = "/etc/worker/id_ed25519";
    options.HostKeyFingerprints["sftp.example.com"] = "SHA256:<fingerprint of the server>";
    options.AllowedLocalRoots.Add("/srv/workflow-data");
});
builder.Services.AddWorkflowWorker(worker => worker.AddSshSteps());
```

| `SshOptions` | Default | Meaning |
|---|---|---|
| `Host`, `Port` | none, `22` | The server |
| `Username` | none | The account, required at start |
| `Password` | none | Password sign-in |
| `PrivateKey`, `PrivateKeyPath`, `PrivateKeyPassphrase` | none | Key sign-in |
| `HostKeyVerification` | `Strict` | `Strict` or `AcceptAny` |
| `HostKeyFingerprints` | empty | Trusted SHA-256 fingerprint for each host name |
| `AllowedLocalRoots` | empty | Folders of the worker that `LocalPath` may be in |
| `MaxInlineTransferBytes` | 65,536 | Largest inline content |
| `MaxListEntries` | 1,000 | Most entries that `Sftp/List` returns |
| `MaxListVisitedEntries` | 100,000 | Most entries read to list or search a folder |
| `MaxDeleteEntries` | 10,000 | Most entries below a folder that one delete removes |
| `ConnectionTimeout`, `SftpOperationTimeout` | 30 seconds, 10 minutes | Connect, and one SFTP operation |
| `AllowRequestConnectionOverride` | `false` | Whether a request may name another `Host` and `Port` |

Keep the password and the key in a secret store or in environment variables, not in a settings file you commit. A request
can change only `Host` and `Port`, through its `Connection` member, and only with `AllowRequestConnectionOverride`. That
setting lets a request send your credentials to any server it names.

With `AddSshSteps("Partner")`, configure the options under the name `Partner` and call
`context.CreateClient<ISftpSteps>("Partner")`. The step names become `Partner/Sftp/Upload` and so on.

### Verify the host key

The host key tells the client that it reached your server and not another one. With `Strict`, the default, a host without
an entry in `HostKeyFingerprints` is refused before a connection is opened, and a server that presents another key is
refused. The failure names the fingerprint that the server presented. The entry is keyed by host name, without the port,
and a `Host` from a request override needs its own entry.

Get the fingerprint from the administrator of the server, or read it on the server:

```bash
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

Use the `SHA256:...` part of the output. A server has one key for each key type, so take the one that the failure names
if it differs. `ssh-keyscan sftp.example.com | ssh-keygen -lf -` reads the keys over the network, which proves nothing
about who answered: compare them over another channel. `AcceptAny` accepts every key and is for finding a fingerprint in
a test setup only.

## 3. Set up FTPS

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<FtpStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddFtpSteps());
```

| `FtpStepOptions` | Default | Meaning |
|---|---|---|
| `AllowedRoots` | empty | Folders of the worker that `LocalPath` may be in |
| `MaxFileBytes` | 1 GiB | Largest file of an upload or download |
| `MaxInlineBytes` | 65,536 | Largest inline content |
| `MaxListEntries` | 1,000 | Most entries that `Ftp/List` returns |
| `MaxListVisitedEntries` | 100,000 | Most entries read to list or search a folder |
| `MaxDeleteEntries` | 10,000 | Most entries below a folder that one delete removes |
| `AllowPlaintext` | `false` | Whether a connection may use FTP without TLS |

With `AddFtpSteps("Partner")`, configure the options under the name `Partner`. The step names become `Partner/Ftp/Upload`
and so on.

### The `ftp` connection

```json
{
  "ConnectionSecrets": { "FileRoot": "/var/run/secrets/connections" },
  "Connections": {
    "partner-ftp": {
      "Type": "ftp",
      "AllowedSteps": [ "Ftp/*", "Connections/Test" ],
      "Host": "ftp.example.com",
      "Auth": { "UserName": "orders", "Password": "secret:file:ftp/password" }
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Host` | none | The server, required |
| `Port` | `21`, `990` with `Implicit` | The port |
| `Auth:UserName`, `Auth:Password` | none | The sign-in, required |
| `Tls` | `Explicit` | `Explicit`, `Implicit` or `None` |
| `CertificateThumbprint` | none | SHA-256 thumbprint of the only certificate to accept |
| `AllowedSteps` | every step | [Which steps may use the connection](connections.md#which-steps-may-use-a-connection) |

`Host`, `Port`, `Auth:UserName`, `Auth:Password` and `CertificateThumbprint` may be
[secret references](connections.md#2-declare-a-connection).

- `Explicit` connects in the clear and turns TLS on (`AUTH TLS`) before it signs in. `Implicit` speaks TLS from the first
  byte, usually on port 990.
- `None` sends the password and every file unencrypted. It works only with `FtpStepOptions.AllowPlaintext`.
- A step connects to `Host` itself. The `Network`, `Limits`, `Retry` and `Timeout` settings of a connection do not apply,
  so private and loopback addresses are not blocked.
- An FTP step gives up after 60 seconds in which the server sends or takes nothing. A transfer that keeps moving has no
  time limit.
- [`Connections/Test`](connections.md#3-test-a-connection) signs in to check the connection. It reads `AllowPlaintext`
  from the options registered without a service key.

### The server certificate

Which certificate is accepted depends on `CertificateThumbprint`:

- without it, one that the operating system of the worker trusts for the name in `Host`, revocation check included
- with it, only the one whose SHA-256 thumbprint it holds

> [!WARNING]
> `CertificateThumbprint` restricts the connection to one certificate: every other one is refused, also one that the
> operating system trusts. The certificate that matches is accepted whatever else is wrong with it: expired, issued for
> another name, revoked or signed by an unknown authority.

Use the thumbprint for a self-signed certificate, or for a private authority that publishes no revocation list. It names
one certificate, so change it when the server renews. Get it from the administrator of the server, or read what the
server presents and compare it over another channel:

```bash
# Explicit TLS
openssl s_client -starttls ftp -connect ftp.example.com:21 </dev/null | openssl x509 -noout -fingerprint -sha256

# Implicit TLS
openssl s_client -connect ftp.example.com:990 </dev/null | openssl x509 -noout -fingerprint -sha256
```

Set `CertificateThumbprint` to the value after `=`. Colons and spaces are allowed.

### TLS version and data connections

- Sessions use TLS 1.2 only. A server that offers nothing but TLS 1.3 cannot be used. With TLS 1.3 an upload can be cut
  off when the data connection closes.
- Data connections are passive and go to `Host`; the address in the answer to `PASV` is ignored. Open the passive port
  range of the server in the firewall.
- Some servers, vsftpd by default, require each data connection to resume the TLS session of the control connection. Set
  `Host` to a host name for such a server, because .NET does not resume a session with an IP address.
- .NET on Linux keeps one TLS session for each host name as written. Steps that run at the same time therefore write the
  name in different cases (`ftp.example.com`, `Ftp.example.com`). Another TLS connection that the process makes to the
  same name can still take a session. This is not tested on Windows.
- If a server still answers `522 ... session reuse required`, give it a host name of its own, or have its administrator
  lift the demand (`require_ssl_reuse=NO` in vsftpd, `TLSOptions NoSessionReuseRequired` in ProFTPD).

## 4. The operations

Both libraries have the same seven, all version `V1`.

| Step | Method | Does | Run again after success |
|---|---|---|---|
| `Sftp/Upload`, `Ftp/Upload` | `UploadV1Async` | Sends a file or inline content | Sends again; fails with `Overwrite = false` |
| `Sftp/Download`, `Ftp/Download` | `DownloadV1Async` | Writes a file, or returns it inline | Downloads again; fails with `Overwrite = false` and a `LocalPath` |
| `Sftp/List`, `Ftp/List` | `ListV1Async` | Lists a folder | Reads again |
| `Sftp/Exists`, `Ftp/Exists` | `ExistsV1Async` | Says whether a path leads to a file or folder | Reads again |
| `Sftp/Move`, `Ftp/Move` | `MoveV1Async` | Moves or renames a file | Succeeds with `AlreadyDone` |
| `Sftp/Delete`, `Ftp/Delete` | `DeleteV1Async` | Deletes a file, link or folder | `Deleted = false`; fails with `IgnoreMissing = false` |
| `Sftp/CreateDirectory`, `Ftp/CreateDirectory` | `CreateDirectoryV1Async` | Creates a folder and missing parents | `Created = false` |

The request and result records start with `Sftp` or `Ftp`, for example `SftpListRequestV1` and `FtpListRequestV1`. Their
members match, apart from the connection: an FTP request begins with a connection name, an SFTP request ends with the
optional server override. A relative remote path is read from the folder that the sign-in leads to. A failed step throws
`StepFailureException`.

This workflow publishes a file under its final name only once it is complete:

```csharp
IFtpSteps ftp = context.CreateClient<IFtpSteps>();

await ftp.UploadV1Async(new FtpUploadRequestV1(
    "partner-ftp", RemotePath: "incoming/orders.csv.part", LocalPath: "/srv/workflow-data/orders.csv"));

await ftp.MoveV1Async(new FtpMoveRequestV1(
    "partner-ftp", Source: "incoming/orders.csv.part", Destination: "incoming/orders.csv", Overwrite: true));
```

This one fetches what a partner left and removes each file once it is here:

```csharp
ISftpSteps sftp = context.CreateClient<ISftpSteps>();

SftpListResultV1 found = await sftp.ListV1Async(new SftpListRequestV1("outbox", Pattern: "*.csv"));
foreach (SftpEntryV1 entry in found.Entries.Where(entry => !entry.IsDirectory && !entry.IsLink))
{
    await sftp.DownloadV1Async(new SftpDownloadRequestV1(entry.FullPath, LocalPath: $"/srv/workflow-data/{entry.Name}"));
    await sftp.DeleteV1Async(new SftpDeleteRequestV1(entry.FullPath));
}
```

### Uploads and downloads

- An upload takes `LocalPath` or `InlineContentBase64`, a download `LocalPath` or `ReturnInlineContent`, never both.
  Inline content is stored in the workflow history.
- `LocalPath` is an absolute path of the worker below an allowed root, and its folder has to exist. With no root, every
  local path is refused. A link that leads out of the roots is refused.
- `Overwrite` is `true` by default for both. `CreateRemoteDirectory` creates missing remote folders before an upload, and
  `ComputeSha256` returns the digest.
- A download is written to a temporary file and moved over the target only when it succeeded. A replaced file keeps its
  permission bits, not its owner, group or access lists.
- An upload writes straight to the remote path, so a failed one can leave a partial file. Upload under another name and
  move it, as above, when a reader must not see that.
- `Ftp/Upload` asks the server for the size afterwards and fails when it differs from the bytes sent. A server without
  `SIZE` is believed. The wrong file stays; a retry replaces it, unless `Overwrite` is `false`, which refuses the retry.
- The SFTP steps limit inline content only. The FTP steps also limit each file to `MaxFileBytes`.
- The file is on the worker that ran the step. Use a shared folder when a later step needs it.

### List and Exists

- `Pattern` matches entry names with `*` and `?`, with case. `Recursive` walks into folders, also those that do not match.
- A result holds at most `MaxListEntries` entries, or the smaller `MaxEntries` of the request. `Truncated` says that
  entries were left out. The order is that of the server.
- The result is stored in the workflow history, so keep the bounds small.
- A link is listed with `IsLink` and size 0 and is not entered. `Exists` follows links.

### Move, delete and links

- `Move`, `Delete` and `CreateDirectory` refuse the root and a path with `.` or `..`. Links on the way to a path are
  followed, as with `rm`.
- The FTP steps also refuse a path with a control character, and a new name that begins or ends with a space.
- `Move` takes a file, not a folder or a link, and the destination folder has to exist. It replaces nothing unless
  `Overwrite` is set. A link at the destination is replaced itself, never what it leads to. A folder is never replaced.
- `AlreadyDone` means that the source is gone and a file is at the destination. The content is not compared, so an older
  file under that name counts too.
- With `Overwrite`, the old file is renamed to `.replaced-...` first and removed at the end. A run that is cut off can
  leave that file beside the destination.
- `Delete` removes a link itself, also inside a folder. A folder with content needs `Recursive`.
- A recursive delete reads the whole tree first and deletes nothing when it holds more than `MaxDeleteEntries` entries. It
  is not atomic: after a failure part of the tree may be gone, and running it again removes the rest.
- `CreateDirectory` leaves a folder that exists, also behind a link, and fails on a link that leads to no folder.

A delete cannot be undone, so test a recursive one against a copy first.

## 5. Where SFTP and FTPS differ

Neither protocol can hold a folder open for the steps. The checks narrow the gap but cannot close it where other users or
programs can write on the server.

| Case | SFTP | FTPS |
|---|---|---|
| Folder swapped for a link during `Delete` | The delete can follow it | Noticed on pure-ftpd and vsftpd, see below |
| Folder swapped for a link during `Move` | The rename can follow it | Can follow it at the destination folder |
| File appears at the destination during `Move` without `Overwrite` | The rename fails | Most servers replace it |
| `Upload` with `Overwrite = false` | The server refuses an existing file | Checked before the transfer, not atomic |
| Upload onto a link | The server follows it | pure-ftpd refuses, vsftpd writes to its target |
| Size of a reply from the server | Not limited | Limited |

- The FTP link checks rest on the server naming the target of a link in its answer to `PWD` and staying in the folder it
  entered. pure-ftpd and vsftpd do. A server that does neither, and lists a link as a folder, is deleted into.
- On vsftpd an upload also writes through a link to a missing file, even with `Overwrite = false`, and creates the target.
- The SSH library takes one reply of a server whole, whatever size it states. Connect only to servers whose host key you
  trust.

### FTP servers without `MLSD`

vsftpd is one. The steps list such a server with `LIST` and read only the `ls -l` form. A server that answers in another
form, such as the MS-DOS form, fails the step. Entries have no `ModifiedAt`, and `Move`, `Delete`, `Exists` and
`CreateDirectory` may read a whole folder to find one entry, which fails past `MaxListVisitedEntries`.

The package read-mes (`src/workflow/Steps/Ssh/README.md`, `src/workflow/Steps/Ftp/README.md`) and the XML documentation of
`ISftpSteps` and `IFtpSteps` hold the finer points.
