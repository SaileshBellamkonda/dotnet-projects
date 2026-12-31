# Network process of the server

`Ssh.Server` can run the network side of each connection in a process of its own. That process reads what the client
sends; the server's process, the monitor, decides. An application cannot set the mode itself: a server with operating
system accounts (`Ssh.Server.Accounts`, [usage](../../guide/ssh/accounts.md)) is always separated. The network process
runs under an unprivileged service account. Without operating system accounts, which only tests run this mode without,
**the commands of users run in the server's process, as the server**. It is written for Linux and Windows; on
Windows CI has run it on Windows Server 2022, as the system account. Without separation everything
runs in the server's process.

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
.NET runtime, that file and the host key files. The PAM service name is the one `pam_start` has to be given.

The server is given signers, not files, so it checks the host key files it knows: those of keys added with
`AddHostKeyFile`, which reads the key from the file (every one, also one that a later call or a removal left unused),
and those named in `HostKeyFiles`, which is internal. A key that the application reads itself and hands over as a signer
is not checked; a key in a token or an agent has no file to check. The command line server adds its host keys with
`AddHostKeyFile` when accounts are on.

**All network processes share one user id.** A network process cannot read the memory or descriptors of another, which
are not dumpable, but it **can signal it, and so end it**: kill(2) asks for no more than the same user. A process that a
client has taken over can therefore end the other connections of the server.

## Windows

CI has run what this section and the next describe on its Windows Server 2022 (`windows-2022`) machines: the tests that
need SYSTEM, with local accounts. Nothing has run on a domain; [the domain checklist](windows-domain-checklist.md) covers
what is left to try there.

The server runs as SYSTEM. A network process is started with `CreateProcessAsUserW` under a token of
`NT AUTHORITY\LocalService` that is restricted with `DISABLE_MAX_PRIVILEGE` and lowered to low integrity, with no
restricting SID (a process does not start with one). Its process descriptor admits SYSTEM only, and the default list of
its token gives everything it creates, its threads too, to SYSTEM only, so no other network process can open it. It is
in a job of its own that ends it with the server, lets it start no other process and limits it to 1 GiB of committed
memory. Where the server is not in a job itself, the job also restricts the user interface; a job with such limits cannot
be nested, so a server that is in a job sets none. Extension points (hooks, layered service providers) are disabled for
the process, and it loads no image of low integrity. It inherits one handle, its end of the channel, and checks its token
before it takes the client. The inheritable copy of that handle exists only while the process is
made; another `CreateProcess` of the host that inherits without a handle list in that moment gets it too.

The process reads its token through a handle that may only query, since it cannot open its own token, and it tells the
server what it found wrong.

The accepted socket goes to it with `Socket.DuplicateAndClose`. Every other carrier, a feed connection included, is
relayed: the process gets, with `DuplicateHandle`, the client end of a pipe pair of its own, and no instance of the feed
pipe leaves the server. A socket a listener of your own has used asynchronously cannot be handed over.

The server does not start unless it runs as SYSTEM and only SYSTEM, the administrators and TrustedInstaller can change
the program, the application folder and the .NET runtime, and only they can read the host key files it knows. The
application folder also has to be readable by LocalService. The named service account is not used.

**What a network process can read (accepted limit).** The token disables no group: the process has to read the program
and the .NET runtime, which folders such as Program Files open to Users. A process a client has taken over can therefore
read what LocalService and its groups, such as Users, Authenticated Users, Everyone and SERVICE, can read, the
application folder included, such as settings, connection strings and key files that the server does not check. It
gets none of these from the server. Keep secrets out of the application folder, or deny LocalService reading them. The
project owner has accepted this limit for now.

**TLS does not end in the network process.** Under the restricted token a TLS server key cannot be loaded
(`Access denied`), and the network process runs no carrier layer on any system. TLS ends in a front end, which holds the
TLS key and no SSH key and passes the SSH bytes to the feed, or in the server's process with
`SshServerOptions.PumpInProcessCarriers`, where the TLS code runs with the server's rights.

The Windows tests that need SYSTEM run through `scripts/pwsh/Invoke-SshSystemTests.ps1`; the cases are in
[the Windows cases](test-cases/windows-00001.md).

## Windows accounts

`UseOperatingSystemAccounts` registers the Windows account lookup, logons, account checks, key reader and the process of
the account. The design differs from the Linux one:

- **Two processes run under the token of the account**, both started by the server with `CreateProcessAsUserW`, each with
  one inherited pipe handle. The key reader runs under a service-for-user token, reads and parses the two key files and
  answers with a bounded message; the server parses only that message. It is in a job that lets it start no other process
  and limits its memory. The process of the account runs shells and commands; its job ends everything it started when the
  login ends, and sets no other limit, so that the programs nest jobs of their own.
- **The profile is loaded** before the process of the account starts and unloaded after nothing of its job runs. A profile
  that cannot be loaded refuses the session, and so does a temporary profile the system loaded in place of it. The profile
  path of a roaming profile is not passed. The environment of the programs is that which the system gives for the token.
  A profile stays loaded when the server's process dies, until the system unloads it.
- **Each logon has its own window station and desktop**, which the system makes, since both processes are started with
  an empty desktop name. No process of an account shares an atom table, a clipboard or a desktop with the server or with
  another logon. The job of the account's process sets no user interface limits: a job nests only where neither sets them,
  and each program has a job of its own. Window stations without a user take from a limited desktop heap, which may bound
  how many logins run programs at once.
- **The place of a login is held** until nothing of its job runs, however long that takes.
- **The accounts have to read the program.** Both processes are the server's program, so the account needs read access to
  the application folder and the runtime, which Program Files gives to Users. Whatever is readable there is readable by
  everybody who logs in: keep secrets out of it.
- **SFTP serves the profile folder**, which is "/" to the client and the start folder. The process of the account opens
  the files with the disk of the local provider, which follows no link that leads out of the folder as it walks a name.
  It cannot keep an empty folder from being turned into a junction while it uses it: that takes another program of the
  account, or of who may write the folder, and reaches only what the account may reach. The policies stay in the server's
  process.
- **Forwarding sockets and the agent pipe** are made by the process of the account. The pipe admits the account only and
  rejects clients over the network, and
  the server takes from that process only a pipe name of the form it gives. Windows lets every account listen on every
  port. The port of a display stays bound by the process of the account until the login ends, on Linux too, and a display
  of Windows takes only a connection whose process, in the system's table of TCP connections, opens and has the account's
  SID. The authority file is written by the process of the account itself, with a protected list. The ports are released
  after the programs of the login are ended; a program that survives that keeps `DISPLAY`. Displays are bounded per login
  (16), not per account across logins. The table gives the id of the process that created a connection: another account's
  process that hands its socket to a child and exits could pass if that id is by then a process of the account. The
  cookie is still required.
- **Keys are changed by the key process**, under the same token as a lookup. Folders are checked and held as for a read; a
  folder or file that is made gets a protected list for the account and the system. New content goes to a file beside the
  target, which `MoveFileEx` puts in its place. Microsoft Learn does not call that atomic and names no partial state for
  a move within a folder; `ReplaceFile` was not taken, since it keeps the list of the old file and documents states in
  which the old file is gone or renamed. A file that the account does not own is not replaced.
- **Only the local administrators are limited.** A member of them logs in only when `PrivilegedAccounts` names it, by a key
  or Kerberos, and with a restricted token. Members of other groups with rights over the system, such as Backup
  Operators, log in as any user does, with the privileges their group gives.
- **Refused passwords are bounded here.** At most 3 refused or running password checks of one account within 30 minutes
  reach the system, so that guessing through the server does not reach the usual lockout thresholds of 5 and more. The
  bound is fixed and in memory. Wrong passwords tried elsewhere count toward the same threshold, and a threshold of 3 or
  less is not protected. A password login of that account is refused meanwhile; key logins are not.

## Failure and limits

| What happens | What the monitor does |
| --- | --- |
| The process cannot be started, or does not answer within the start time | Closes the connection and audits `network-process-failed` |
| The process ends without saying that it leaves | Ends the connection and audits `network-process-ended` with the exit code |
| As many processes run as `MaximumProcesses` allows | Closes the new connection with no process |

A connection is never served in the server's process instead. There is no limit per account.

## Front ends

The server takes two kinds of carrier: a connected socket, which it hands to the network process (a custom listener
says so with `ISshSocketCarrier`), and a connection on its feed. Any other carrier, in memory or with layers on it, would
be read by code in the server's process; it is refused unless `SshServerOptions.PumpInProcessCarriers` is set, and a
server with carrier layers does not start without it.

A web server or a listener that needs code of its own is a **front end**: a process under an account of its own that
holds no key. It passes each carrier to `SshFrontEndRelay`, which opens one connection to the feed
(`SshFrontEndFeedListenerFactory`, selected with `UseListener`). The relay does not run as root, and checks that the
process it reached is the server's.

The front end is taken to be compromised. On Linux the feed socket belongs to its account alone (mode 0600) and the
server checks the peer of each connection. The server never reads what arrives. The SSH connection is end to end, so a
front end can delay, drop or watch the encrypted bytes and cannot log anyone in.

On Windows the feed is a named pipe, `\\.\pipe\<name>`. Its list admits SYSTEM, the server and the front end account,
which may read and write and cannot make an instance of its own; remote clients are refused, and the server does not start
when the name is taken. The relay goes on only when SYSTEM owns the pipe, and does not run as SYSTEM or as an
administrator. A pipe cannot end one direction only, so the end of what the client sends closes the connection. A relay
whose client takes no more notices that the server closed the pipe only once nothing is left to read in it.

Accounts are told apart by user id: the front end account may not have that of the server or of the network processes.

**The server does not know the client's address on the feed.** The relay sends the address ahead of the client's bytes,
the network process reads it, and it is audited with the property `reported` only. No decision rests on it: a key with a
`from` restriction is refused, a server with a list of allowed or denied networks refuses every feed connection, PAM is
given `unknown.invalid` as the remote host, so that the login does not look like one without a
network (the manual pages pam_access(8) and access.conf(5) do not say what a login without a remote host is), the attempt guard
and the limits per source count no address, and an authentication policy is given none. What remains are the limits of
the whole server and `MaximumConnections` of the feed. A front end that needs limits per client address applies them
itself.

The cases are in [the front end cases](test-cases/front-ends-00001.md).

## What is missing

- Without operating system accounts, programs of users do not run as the user. The network process has an account of its own, but no `chroot`, seccomp
  filter or network namespace.
- `ISshCarrierServer` takes a socket carrier only; the connection it gives back can send global requests, be
  disconnected and be waited for, and opens no channel. Other carriers go to the relay, see [front ends](#front-ends).
- A carrier layer (TLS, proxy protocol, a layered WebSocket) is not run by the network process.
- A session channel handler of a consumer that hosts its sessions itself is not kept for resume: the server's process
  keeps only the sessions of the resume package.
- Agent and X11 forwarding are made for operating system accounts only.
- [Middleware](middleware.md#network-process) run in the server's process, never in the network process. Without operating
  system accounts, the SFTP and session forwarding ones are therefore not run.
- With operating system accounts, the process of the account connects and listens for TCP, agent and X11 forwarding. The
  server's process judges each target and endpoint with its policies and tells the process that and nothing else; the
  network process only carries the bytes to the client's channels.
- SFTP is made for operating system accounts: the network process parses the protocol, the server's process applies the
  path policies, approval, quota, bandwidth, locks and audit to each file operation, and the process of the account
  carries it out. A file operation is taken only from a connection that was allowed the subsystem.
- [Session resume](resume.md#a-server-with-a-network-process-of-its-own) keeps the sessions in the server's process.
- With operating system accounts, the publickey subsystem is served: the server's process carries out its requests for
  the user of its own login record, and keys in the home folder are written by a process of the account.
- The server's process opens no channel to the client of its own. A global request of the server's code is sent by the
  network process, which says what the client answered.
- A password, or a password and its replacement together, of more than 256 KiB ends the connection: the largest packet
  of the default limits.
- The server's process measures and traces the connections, key exchanges and authentication itself. Channels and
  sessions the network process measures and reports; the server's process takes only values of this library's lists and
  marks them with `ssh.reported`. A consumer's own error types count as `other`. Audit does not rest on these reports.

A server with operating system accounts logs nobody in without proof: `AllowsNone` of an authentication requirement
is refused and logged. Recording and output observers work in the server's process on the bytes it moves, and the
process of the account says whether its terminal echoes. A disconnect or drain ends the network process and the
processes of the account, those of held sessions included. See [the operations cases](test-cases/operations-00001.md).

The server, policy, terminal, administration and TCP forwarding tests run over this mode when
`GOLDBULL_SSH_TEST_AUTHORITY` is `Remote`; `RemoteExclusions.cs` of a project names the ones that do not, each with why.
The SFTP server tests run in one process only, since a separated server serves SFTP for operating system accounts alone.

The start check does not compare request handlers, protocol extensions or forwarding protocols, so a network process
that registers others than the server starts without complaint and refuses what it does not have.

The options are `SshServerSeparationOptions`. The cases are in
[the network process cases](test-cases/separation-00001.md) and
[the identity cases](test-cases/separation-00002.md).
