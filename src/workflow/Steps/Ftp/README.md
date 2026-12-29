# GoldBull.Workflow.Steps.Ftp

Workflow steps that transfer, list, move and delete files over FTPS. Every step names a connection of type `ftp`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Ftp
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Ftp;

builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<FtpStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddFtpSteps());
```

Give `AddFtpSteps` a service key to register a second set with its own folders and limits.

## Connection

| Setting | Meaning |
|---------|---------|
| `Type` | `ftp` |
| `Host` | The server |
| `Port` | 21 by default, 990 with implicit TLS |
| `Auth:UserName`, `Auth:Password` | The sign-in |
| `Tls` | `Explicit` (default), `Implicit`, or `None` where `FtpStepOptions.AllowPlaintext` is set |
| `CertificateThumbprint` | The SHA-256 thumbprint of the only server certificate to accept |

## Uploads

After an upload the server is asked for the size of the file, and the step fails when it differs from the bytes sent. A server that does not
offer `SIZE`, or refuses it, is believed when it confirms the transfer. A file of the wrong size stays on the server: a retry overwrites it,
unless the request sets `Overwrite` to `false`, in which case the retry is refused.

## Files and folders

- Paths are those of the server; a relative one is read from the folder the sign-in leads to. A path with a control character is refused, and so
  is a new name that begins or ends with a space, which pure-ftpd stores as an underscore.
- `Ftp/List` returns at most `MaxListEntries` entries, reads at most `MaxListVisitedEntries` from the server, says when it left entries out, and
  never enters a link.
- `Ftp/Move` and `Ftp/Delete` act on a link itself, never on what it leads to. Links on the way to a path are followed. `Ftp/Move` replaces
  nothing unless the request sets `Overwrite`.
- A recursive delete is off by default and deletes nothing when the tree holds more than `MaxDeleteEntries` entries.
- An upload does not look for a link at its destination: pure-ftpd refuses one, vsftpd writes to the file it leads to.
- A server without `MLSD` is listed with `LIST`. Only the form of `ls -l` is read there, entries have no time, and `Ftp/Move`, `Ftp/Delete`,
  `Ftp/Exists` and `Ftp/CreateDirectory` may read a folder to find one entry, up to `MaxListVisitedEntries`.

### What FTP cannot guarantee

FTP names every entry by its path and has no command that leaves the links on the way alone. The steps enter a folder, ask the server what it is
called, and act on entries by their name in it. Keep in mind where others can write on the server:

- The check rests on the server naming the target of a link in its answer to `PWD` and staying in the folder it entered. pure-ftpd and vsftpd
  do. On a server that does not, a folder swapped for a link during a step takes the step with it, and a link that the server also lists as a
  folder is deleted into.
- `Ftp/Move` to another folder names that folder by its path: a link swapped in between the check and the rename is followed. Most servers
  also rename onto a file, so one that appears at the destination in that moment is replaced even without `Overwrite`.

## A server that stops answering

A step gives up when the server says nothing, or takes nothing, for 60 seconds: in a reply, in a TLS handshake, or in the middle of a transfer
or a listing. That is no limit on a transfer, which may take as long as it moves. A step can take about twice that to return, because the reply
that ends a transfer is waited for too. Cancelling the step ends it within a few seconds. `Connections/Test` gives up after its own
shorter time.

## TLS

- Without a `CertificateThumbprint`, a server certificate is accepted when the operating system trusts it for the name in `Host`, its
  revocation included.
- With a `CertificateThumbprint`, only the certificate of that SHA-256 thumbprint is accepted, on every connection, and also the test of the
  connection refuses any other, one that the system trusts too. The pinned certificate is accepted whatever else is wrong with it, an expired
  one included. Change the setting when the server renews its certificate. A private authority that publishes no revocation list needs the pin.
- The login and the data are sent over TLS only, unless `Tls` is `None`.
- Sessions use TLS 1.2. With TLS 1.3 a data connection can be reset when an upload closes it, and the server then keeps a cut file.
- A server that requires the TLS session of the control connection on each data connection, as vsftpd does by default, needs a host name in
  `Host`: .NET does not resume a session with an IP address.
- .NET on Linux keeps one TLS session for a host name as written, so steps that run at the same time write the name in different cases
  (`ftp.example.com`, `Ftp.example.com`) and each keeps its session, also against several servers or ports of one name. A name with n letters
  keeps 2^n sessions apart. Another TLS connection that the process makes to the same name by other means can still take a session. This is not
  tested on Windows.
- Where a server still answers `522 ... session reuse required`, its administrator can lift the demand (`require_ssl_reuse=NO` in vsftpd,
  `TLSOptions NoSessionReuseRequired` in ProFTPD), or give it a host name of its own.
- The address in the answer to `PASV` is ignored; data connections go to `Host`.

## Steps

| Step | What it does |
|------|--------------|
| `Ftp/Upload` | Uploads a file of the worker or small inline content. |
| `Ftp/Download` | Writes a remote file to the worker, or returns small content inline. |
| `Ftp/List` | Returns the entries of a folder, up to a bound. |
| `Ftp/Exists` | Says whether a path leads to a file or a folder. |
| `Ftp/Move` | Moves or renames a file. |
| `Ftp/Delete` | Deletes a file, a link or a folder; a folder with content needs `Recursive`. |
| `Ftp/CreateDirectory` | Creates a folder with the folders above it. |

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- `GoldBull.Connections`, which `AddConnections` comes from.
- An FTP server with TLS and an account on it.

## Documentation

[Transferring files with SFTP and FTPS](https://saileshbellamkonda.github.io/dotnet-projects/workflow/file-transfer.html)
