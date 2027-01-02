# Running PowerShell from a workflow

> **Scope**: the `PowerShell/Invoke` step of `GoldBull.Workflow.Steps.PowerShell`, which runs a configured script file on
> the worker, on a remote host over SSH, or over WinRM.

## 1. Before you use it

> [!WARNING]
> Run this step on a dedicated worker with a narrow identity. A workflow author can name any script and connection the
> worker admits, and a script does whatever the account of the worker, or of the connection, may do.

- A script file is trusted code. The step limits which file runs, not what it does.
- The operator installs `pwsh`. The package does not bring one.
- Every parameter that the options do not mark as secret is kept in the workflow history and is visible there.
- What a script writes lands in the history too. A script must not print secrets.
- A run is not safe to repeat by default. Schedule it with one attempt unless the script is repeatable.

## 2. Set up

```bash
dotnet add package GoldBull.Workflow.Steps.PowerShell
```

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<PowerShellStepOptions>(options =>
{
    options.PwshPath = "/usr/bin/pwsh";
    options.ScriptRoot = "/opt/workflow/scripts";
    options.AllowedHosts.Add("web1.example.com");

    PowerShellScriptOptions restart = new() { File = "restart-site.ps1" };
    restart.Parameters.Add("Site");
    restart.SecretParameters["ApiToken"] = "secret:env:DEPLOY_TOKEN";
    restart.AllowedTargets.Add("web1");
    options.Scripts["restart-site"] = restart;
});
builder.Services.AddWorkflowWorker(worker => worker.AddPowerShellSteps());
```

`AddPowerShellSteps` takes an optional key. With `AddPowerShellSteps("ops")` the options have the name `ops`, the step
runs as `ops/PowerShell/Invoke`, and a workflow calls `context.CreateClient<IPowerShellSteps>("ops")`.

```csharp
IPowerShellSteps powershell = context.CreateClient<IPowerShellSteps>();

PowerShellInvokeResultV1 result = await powershell.InvokeV1Async(new PowerShellInvokeRequestV1(
    "restart-site",
    new Dictionary<string, JsonElement> { ["Site"] = JsonSerializer.SerializeToElement("shop") },
    Target: "web1"));
```

## 3. Configure scripts

Nothing runs until it is listed. A refused request starts no process.

| `PowerShellStepOptions` | Default | Meaning |
|---|---|---|
| `PwshPath` | none | The `pwsh` program, as an absolute path |
| `ScriptRoot` | none | The absolute folder that holds the script files |
| `Scripts` | empty | The scripts a request may name, case-sensitive |
| `AllowedHosts` | empty | The hosts a connection of a target may name; compared without case |
| `DefaultTimeout` | 5 minutes | The time of a run whose request gives none |
| `MaxTimeout` | 1 hour | The longest time a request may ask for |
| `MaxOutputLength` | 65,536 | The characters kept of the output, and of the errors |

| `PowerShellScriptOptions` | Default | Meaning |
|---|---|---|
| `File` | none | A `.ps1` file below `ScriptRoot`, also after links are followed |
| `Parameters` | empty | The parameter names a request may pass |
| `SecretParameters` | empty | Parameters the step fills itself, as name to `secret:{scheme}:{reference}` |
| `AllowedTargets` | empty | Connection names the script may run on |
| `AllowLocal` | `false` | Whether the script may run on the worker, with no target |

The values of a request travel to `pwsh` as data on its standard input, and are splatted into the script file. They never
become command text. A name that is not declared is refused, and so is a parameter that the options mark as secret.
Values keep their JSON kind: text stays text, also when it looks like a date.

A script reached on a remote host is copied there for the run and removed afterwards. It cannot use `$PSScriptRoot` to
read files next to it.

Keep `ScriptRoot` outside every folder that any step or other user can write to.

## 4. Remote targets

A target is the name of a connection of type `pssh` or `winrm`. Both types are guarded: another step reaches such a
connection only when its `AllowedSteps` names that step. See [Workflow connections](connections.md).

### SSH

```json
"Connections": {
  "web1": {
    "Type": "pssh",
    "Host": "web1.example.com",
    "Auth": { "UserName": "deploy" },
    "KeyFile": "/etc/workflow/keys/deploy",
    "KnownHostsFile": "/etc/workflow/known_hosts"
  }
}
```

`Port` is optional and 22 by default. The worker needs `ssh` and `pwsh` 7.3 or later, and the server needs a
`powershell` subsystem in its `sshd_config`.

- Only a key signs in. PowerShell SSH remoting cannot take a password, so a connection with one is refused. A key with a
  passphrase does not work either.
- The host key is always checked against `KnownHostsFile`, which is required. No setting relaxes that, and no other known
  hosts file is consulted. The path holds no space, quote, `%`, `$` or wildcard.
- The key file must be readable by the account of the worker only, or `ssh` refuses it.

### WinRM

WinRM works from a Windows worker only. On another system the step fails and names SSH.

A connection has `Type` `winrm`, `Host`, `Auth:UserName` and `Auth:Password`. `UseSsl` is `true` by default, with port
5986; with `false` the port is 5985. No setting skips the certificate checks. The password travels to `pwsh` on standard
input only.

### Testing a connection

[`Connections/Test`](connections.md) opens a session to the host with the unkeyed options and closes it again.

## 5. Output and errors

The result holds `Output`, `Errors`, `ExitCode` and `Truncated`. `Output` is what the script returned and wrote to the
host, formatted as text. `Errors` holds its error records. `ExitCode` is the code the script, or its last native program,
ended with, and 1 after a terminating error. Text written with `[Console]::WriteLine` is not returned.

With `FailOnError`, which is the default, an exit code other than zero or an error of the script fails the step. Text
that a native program writes to its error stream is no error. A failure names the script or the connection, never a
value, an output or an error. Set `FailOnError` to `false` when the workflow needs the error text.

Each text is cut at `MaxOutputLength`. `OmitOutput` leaves both out of the result and the history.

The step replaces the secrets it knows with `[redacted]`: the secret parameters, the password of a WinRM connection and
connection settings read from a secret reference. It does not find a secret that a script encodes or changes.
Each secret is looked for as given, trimmed, with LF and with CRLF line ends, as a JSON text writes it, and line by
line for lines of eight characters or more.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

## 6. Timeouts and cancellation

A run past its time, or a cancelled step, ends the local `pwsh` with the processes it started. A command that already
runs on a remote host may continue there. Check the target before you run it again.

A timeout or a cancellation also leaves the copy of the script on an SSH or WinRM target, in a folder named `gb-pwsh-*`
in the temporary folder of the account. Outside Windows only that account can read it. Remove such folders on the target
from time to time.

`IdempotencyKey` arrives as `$env:GB_IDEMPOTENCY_KEY` where the script runs. Give a script with an effect a key and let
it check it.
