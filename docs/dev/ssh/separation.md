# Network process of the server

`Ssh.Server` can run the network side of each connection in a process of its own. That process reads what the client
sends; the server's process, the monitor, decides. The mode is internal and unfinished: an application cannot turn it on.
The network process runs under an unprivileged service account, but **the commands of users still run in the server's
process, as the server**. It runs on Linux only. Without it everything runs in the server's process.

## The two processes

The server starts a program, by default itself, once per connection. It gives that process the client's socket, or one end
of a relay where the carrier is no plain socket, and one end of a channel to the monitor. The first line of the program's
`Main` calls `SshServerProcess.TryRunChildAsync` with a registration that holds no host key.

| The monitor | The network process |
| --- | --- |
| Holds the host keys, verifies every proof, decides who is logged in | Reads and writes the packets of the client |
| Asks the policies, runs commands, opens forwarded connections | Asks for each of these over the channel |
| Writes the audit trail | Has no audit sink |

The monitor takes the network process to be hostile. A request that is unknown, too long, malformed, out of state or over
its rate ends the process and the connection, is audited, and counts against the client's address. What the process
reports about events is recorded with the property `reported`, as are its words on why the connection ended.

At the start the server runs the program once. It does not start when the two processes differ in version, or in the names
of their algorithms, subsystems or channel types.

## Identity

The server runs as root. Before it reads anything, a network process takes the service account, `goldbull-ssh` unless
configured, and proves that in each of its threads; when it cannot, it ends. It can gain no new privileges.

The server does not start unless the account is unprivileged, is not `nobody`, has a group of its own and is in no other,
the PAM service file of the server is in `/etc/pam.d`, and root alone can change the program, the application folder, the
.NET runtime, that file and the named host key files. The PAM service name is the one `pam_start` has to be given.

**All network processes share one user id.** A network process cannot read the memory or descriptors of another, which
are not dumpable, but it **can signal it, and so end it**: kill(2) asks for no more than the same user. A process that a
client has taken over can therefore end the other connections of the server.

## Failure and limits

| What happens | What the monitor does |
| --- | --- |
| The process cannot be started, or does not answer within the start time | Closes the connection and audits `network-process-failed` |
| The process ends without saying that it leaves | Ends the connection and audits `network-process-ended` with the exit code |
| As many processes run as `MaximumProcesses` allows | Closes the new connection with no process |

A connection is never served in the server's process instead. There is no limit per account.

## What is missing

- Without operating system accounts, programs of users do not run as the user. The network process has an account of its own, but no `chroot`, seccomp
  filter or network namespace.
- A carrier that a caller hands to the server is refused.
- The publickey subsystem and session resume are not served.
- Agent and X11 forwarding are made for operating system accounts only.
- With operating system accounts, the process of the account connects and listens for TCP, agent and X11 forwarding. The
  server's process judges each target and endpoint with its policies and tells the process that and nothing else; the
  network process only carries the bytes to the client's channels.
- SFTP is made for operating system accounts: the network process parses the protocol, the server's process applies the
  path policies, approval, quota, bandwidth, locks and audit to each file operation, and the process of the account
  carries it out. A file operation is taken only from a connection that was allowed the subsystem.
- A session is not resumed, and the server's process sends the client no global request of its own.
- A password of more than 4096 bytes ends the connection.
- What the network process measures and traces is not brought to the server's process, which traces no authentication.

The tests of `Ssh.Server.Tests` run over this mode when `GOLDBULL_SSH_TEST_AUTHORITY` is `Remote`;
`RemoteExclusions.cs` names the ones that do not, each with why. The other test projects run in one process only.

The options are `SshServerSeparationOptions`. The cases are in
[the network process cases](test-cases/separation-00001.md) and
[the identity cases](test-cases/separation-00002.md).
