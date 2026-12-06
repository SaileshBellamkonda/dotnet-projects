# GoldBull.DTFx.Activities.Ssh

Lets a Durable Task Framework orchestration work with a remote host over SSH: run a command or a list of commands,
probe connectivity, and upload or download files over SFTP. Credentials stay in the worker's configuration and never
travel in activity input.

## Install

```bash
dotnet add package GoldBull.DTFx.Activities.Ssh
```

## Usage

```csharp
using GoldBull.DTFx.Activities.Ssh;
using Microsoft.Extensions.DependencyInjection;

services.Configure<SshOptions>(options =>
{
    options.Host = "host.example.com";
    options.Username = "deploy";
    options.PrivateKeyPath = "/run/secrets/deploy_key";
    options.HostKeyFingerprints["host.example.com"] = "SHA256:...";
});
services.AddDurableTaskWorker(worker => worker.AddSshActivities());
```

Then, inside an orchestration:

```csharp
ISshActivities ssh = context.CreateClient<ISshActivities>();
SshCommandResultV1 result = await ssh
    .ExecuteCommandV1Async(new SshCommandRequestV1("uptime"))
    .ConfigureAwait(true);
```

`ISshActivities` also has `ExecuteScriptV1Async` and `TestConnectionV1Async`. `ISftpActivities` has `UploadV1Async`
and `DownloadV1Async`.

Defaults are strict:

- A host without an entry in `HostKeyFingerprints` is refused (`HostKeyVerification` is `Strict`).
- SFTP requests that name a `LocalPath` are rejected until you add directories to `AllowedLocalRoots`.
- A request cannot redirect the connection to another host unless `AllowRequestConnectionOverride` is set.

Running a command is not idempotent: do not retry it blindly.

## What you also need

- `GoldBull.DTFx.Core` (installed with this package). The SSH transport is SSH.NET.
- An `LLL.DurableTask` backend for the worker.

## Documentation

- [DTFx overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/index.md)
- [Authoring guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/authoring.md)
