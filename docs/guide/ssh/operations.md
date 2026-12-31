# SSH operations

## Audit and telemetry

[The audit trail](audit.md) records logins, channels and file operations, chains them and exports them to syslog.
[Telemetry and logs](telemetry.md) lists the meters, traces and event ids.

## Policies and defence

`AddAccessPolicy` (`Ssh.Server.Policy`) registers one `SshAccessPolicy` as authorization, path and forwarding policy.
With no rule it allows nothing, not a login either. A rule can require approval; a held request waits for the approver
selected with `UseApprover`. A server does not start with a rule that it cannot read.

`AddAddressPolicy` and `UseAttemptGuard` decide which client addresses are served and how failed logins are limited.
`Ssh.Profiles.Cnsa` restricts algorithms to the CNSA set with `UseCnsaProfile`.

## Session recording

`Ssh.Recording` records terminal sessions of a server, in a format of our own.

```csharp
server.ConfigureObservability(observability => observability.AddSessionRecording("my-app", options =>
{
    options.Enabled = true;
    options.Directory = "/var/lib/my-app/recordings";
}));
```

It records nothing until `Enabled` is set. By default input is not recorded, and input typed without echo is left out even
when input is. A server does not start with recording on and no directory or storage. `SshRecordingPlayer` plays a
recording back.

## Administration

`AddAdministration` (`Ssh.Server.Admin`) adds `ISshServerAdministration`: list and end connections, watch a session,
drain and reload. A reload cannot turn [operating system accounts](accounts.md) or separation on or off.
`UseAdministrationAuthorizer` says who may do what, and `AddAdministrationTransport` makes it reachable
from outside the process. A watched user can be told with a notice.

A server that drains refuses new sessions and requests to listen on a TCP address or a Unix socket. It does not refuse
agent or X11 forwarding of a session that is open.

A reload that drops a [middleware](extensibility.md#middleware) is applied and logs warning 18229 with its name.

## Approval and time limits

A held request waits for the approver up to `SshServerOptions.ApprovalTimeout`, 5 minutes by default. A held login also
stays within the time limit of authentication. While a decision about a channel or request is pending, the connection
is not ended as idle, so an idle connection can last its idle timeout plus one approval timeout; two approvals on one
request can take longer. Replies to global requests keep their order, so a client's keepalive waits behind a pending one.

## Automation

`SshAutomation` (`Ssh.Automation`) waits for prompts on a channel and answers them. It works on the output text with
control functions removed and does not emulate a screen.

## Our own designs

No RFC or draft defines these, so they work only between GoldBull peers:

| Feature | Package | What it does |
|---|---|---|
| Session resume | `Ssh.Resume`, `Ssh.Resume.Server` | keeps the programs of a session running across a network loss |
| Connection broker | `Ssh.Broker` | lets processes of one user share one authenticated connection |

Resume is off by default, and both sides have to enable it: `AddSessionResume` on the client and
`AddSessionResumeServer` on the server. `ISshResumableClient` opens the resumable sessions.

The broker is added with `AddSshBroker` and an `ISshBrokerTargetResolver`, and shares nothing until
`SshBrokerOptions.Enabled` is set. Only processes of the broker's user can use it, over a Unix socket on Linux and a
named pipe on Windows. The server's separated mode has run on Windows in CI only, and [operating system accounts](accounts.md#windows) turn it on. A pooled or shared
connection [is not always what it looks like](client.md).