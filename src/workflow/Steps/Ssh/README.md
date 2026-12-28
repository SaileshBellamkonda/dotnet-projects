# GoldBull.Workflow.Steps.Ssh

Ready-made workflow steps to run commands and scripts on a remote host over SSH, test a connection, and upload,
download, list, look for, move, delete or create files and folders over SFTP. Built on SSH.NET.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Ssh
```

## Usage

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Ssh;

builder.Services.Configure<SshOptions>(options =>
{
    options.Host = "server.example.com";
    options.Username = "deploy";
    options.PrivateKeyPath = "/etc/worker/id_rsa";
    options.HostKeyFingerprints["server.example.com"] = "SHA256:<base64 fingerprint of the server's host key>";
});
builder.Services.AddWorkflowWorker(worker => worker.AddSshSteps());

// Inside a workflow:
ISshSteps ssh = context.CreateClient<ISshSteps>();
SshCommandResultV1 result = await ssh.ExecuteCommandV1Async(
    new SshCommandRequestV1("uptime") { Options = SshRequestOptions.OnNonZeroExitRaiseException });
```

`AddSshSteps` registers both `ISshSteps` and `ISftpSteps`. The secure defaults matter:

- Host keys are checked strictly: a host without an entry in `HostKeyFingerprints` is refused.
- Local file paths for SFTP are refused until you add directories to `AllowedLocalRoots`.
- A request cannot redirect to another host unless `AllowRequestConnectionOverride` is `true`.
- Command output is truncated at `MaxOutputLength` characters, and results are stored in the workflow history.
- `Sftp/List` returns at most `MaxListEntries` entries, reads at most `MaxListVisitedEntries` from the server, says
  when it left entries out, and never follows a link into another folder.
- `Sftp/Delete` and `Sftp/Move` act on a link itself, never on what it leads to. Links on the way to a path are
  followed. Both refuse the root and a path with `.` or `..`.
- A recursive delete is off by default and deletes nothing when the tree holds more than `MaxDeleteEntries` entries.
  `Sftp/Move` replaces nothing unless the request sets `Overwrite`.
- SFTP cannot hold a folder open: whoever can write on the server can still swap a folder for a link between a step's
  last check and its change.
- SSH.NET takes one reply of a server whole, whatever size the reply states, so connect only to servers whose host
  key you trust.

With `AddSshSteps("Bastion")`, configure the options under that name and call
`context.CreateClient<ISshSteps>("Bastion")`.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- An SSH server and an account on it.

## Documentation

- [Transferring files with SFTP and FTPS](https://saileshbellamkonda.github.io/dotnet-projects/workflow/file-transfer.html)
- [Step libraries: SSH](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#6-ssh)
