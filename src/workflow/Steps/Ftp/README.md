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
