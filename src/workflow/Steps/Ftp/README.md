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
| `CertificateThumbprint` | The SHA-256 thumbprint of a certificate the operating system does not trust |

## Uploads

After an upload the server is asked for the size of the file, and the step fails when it differs from the bytes sent. A server that does not
offer `SIZE`, or refuses it, is believed when it confirms the transfer. A file of the wrong size stays on the server: a retry overwrites it,
unless the request sets `Overwrite` to `false`, in which case the retry is refused.

## TLS

- A server certificate is accepted when the operating system trusts it for the name in `Host`, its revocation included, or when its SHA-256
  thumbprint is the `CertificateThumbprint` of the connection. A pinned certificate is accepted whatever else is wrong with it, an expired one
  included. A private authority that publishes no revocation list needs the pin.
- The login and the data are sent over TLS only, unless `Tls` is `None`.
- Sessions use TLS 1.2. With TLS 1.3 a data connection can be reset when an upload closes it, and the server then keeps a cut file.
- A server that requires the TLS session of the control connection on each data connection needs a host name in `Host`: .NET does not resume a
  session with an IP address.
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
