# SSH server with operating system accounts

`Ssh.Server.Accounts` makes the users of an [SSH server](server.md) the accounts of the operating system. PAM checks
their passwords and admits their logins, their login keys are read from their home folders, and shells, commands, SFTP
and forwarding run as the account that logged in.

> [!IMPORTANT]
> The sections up to [Windows](#windows) describe Linux. The same two calls serve Windows, where setup, logins and limits
> differ. Windows support is new: it has been tried only on a Windows Server 2022 build machine with local accounts, never
> on a domain.

## Requirements

- A server that runs as root.
- `libpam.so.0` of the system, and a PAM service file of the server, `/etc/pam.d/goldbull-ssh`.
- A service account named `goldbull-ssh`.
- glibc 2.28 or later, or musl 1.2.5 or later, for reading login keys.
- glibc 2.34 or later on x86-64 or Arm64 for shells and commands of the built-in terminal handler.

## The processes

The server stays in one process, which holds the host keys, decides who is logged in, asks the policies and writes the
audit trail. It starts its own program again for further processes:

| Process | Runs as | Does |
|---|---|---|
| Network process, one per connection | `goldbull-ssh` | reads and writes what the client sends |
| Key reader, one per key lookup | the user | reads or changes the login keys of one account |
| PAM helper, one per connection at most | root | checks the password, holds the PAM session |
| Process of the account, one per login | the user | runs shells and commands, opens files and forwarding sockets |

The network process is taken to be hostile: what it asks for is judged by the server, and a request that is not allowed
ends the connection. A server with accounts is always separated in this way, and there is no setting that turns it off.
Nor does a [reload](operations.md): a configuration that would turn accounts or separation on or off is refused, the
refusal is audited and the configuration in force stays. Start the server anew to change that.

## Write the program

The program has to register the same features twice: for the server, and for the processes the server starts. Put them in
one method and call it from both places. The call of `SshServerProcess.TryRunChildAsync` comes first in `Main`, and the
services built there hold no host key, listener or secret.

```csharp
static void AddAccounts(ISshServerBuilder server)
{
    server.UseOperatingSystemAccounts("my-app");
    server.UseTerminalHandler("my-app");
    server.ConfigureChannels(channels => channels.AddSftpServer("my-app", options => options.Enabled = true));
    server.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding("my-app"));
}

if (await SshServerProcess.TryRunChildAsync(args, () =>
{
    ServiceCollection child = new();
    AddAccounts(child.AddSshServer());
    return child.BuildServiceProvider();
}))
{
    return Environment.ExitCode;
}
```

Then register the server itself in the host:

```csharp
ISshServerBuilder server = services.AddSshServer();
AddAccounts(server);
server.AddHostKeyFile("my-app", "host", "/etc/my-app/host_key");
server.AddAccessPolicy("my-app", "rules", options =>
{
    foreach (SshSessionAccessKind kind in new[] { SshSessionAccessKind.Login, SshSessionAccessKind.Shell, SshSessionAccessKind.Command })
    {
        options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = kind, UserName = "deploy" });
    }
});
```

As on any server, nothing is allowed until a policy allows it: SFTP also needs path rules, and forwarding needs a rule
that allows it.

The server does not start when the two registrations differ in their algorithms, subsystems or channel types. Request
handlers, protocol extensions and forwarding protocols are not compared, so a network process that lacks one starts and
refuses what it does not have.

Register what else you use in the same method: `AddSessionResumeServer`, `AddPublicKeySubsystem`, `AddAgentForwarding`
and `AddX11Forwarding` work with accounts.

## Set up the system

### Service account

```bash
useradd --system --user-group --no-create-home --shell /usr/sbin/nologin goldbull-ssh
```

The account must not be root or `nobody`. Its primary group has to be its own, and it has to be in no other group. Give
it no files.

### PAM service file

The server does not start without `/etc/pam.d/goldbull-ssh`. On Debian and Ubuntu a start is:

```text
@include common-auth
account required pam_nologin.so
@include common-account
@include common-session
```

The `auth` lines decide passwords. The `account` and `session` lines run at every login, a login by key included, so
limits, environment and access rules set there apply to all of them.

### Files that root alone may change

The server does not start unless root owns, and nobody else can write, the program, every file of the application folder
and of the .NET runtime, the PAM service file, and every folder on the way to them. Every account has to be able to read
the program, the application folder and the runtime, since the processes above run it under their own identity. Publish
the application into a folder of its own, outside any home folder.

Add each host key with `AddHostKeyFile`, so that the start covers its file too: root has to own it, with no access for
others (mode `0600`), in folders that only root can change. For an encrypted file, pass the passphrase and keep it
unchanged until the server has started.

> [!WARNING]
> A key that you read yourself and add with `AddHostKey` is handed to the server in memory, so no file of it is checked.

## Login

The server offers the methods `publickey` and `password`. To accept keys only, set an authentication policy that requires
`publickey`. The `gssapi-with-mic` method of [GSSAPI](identity.md) can be added too.

### Passwords

PAM checks the passwords of the accounts, and a password verifier you registered is not used. Limits:

- A password cannot be changed over SSH. A login with an expired password or an expired account is refused.
- The password is the answer to the first hidden prompt of PAM. A stack that asks for more, such as a second factor,
  refuses the login.
- A refused attempt is answered no sooner than 4 seconds after it arrived (`MinimumRefusalTime`). A slow account module or
  an approval can still make the refusal of a right password come later than that of a wrong one.
- At most 20 passwords are checked at once, and 4 for one client address (`MaximumPamHelpers`,
  `MaximumPamHelpersPerSource`).

### Login keys

A key reader reads two files below the account's home folder, as the account:

| File | Format |
|---|---|
| `.goldbull-ssh/authorized_keys.json` | the format of these libraries |
| `.ssh/authorized_keys` | the text format, one key per line |

`docs/dev/ssh/key-formats.md` lists the options of the text format that are applied. A line with an option that is not
supported is rejected. For a key that is in both files, the entry of the library's file alone counts.

A file, and every folder from `/` to it, has to belong to the account or to root and must not be writable by its group or
by others. Symbolic links below the resolved home folder are refused, and a file has at most 1 MiB. A file that is
refused fails the whole lookup, and the audit trail says why.

The files replace the key store of other servers. Do not register a key store or a public key verifier of your own unless
you mean to replace them.

> [!IMPORTANT]
> Options in these files do not restrict the user who owns them. A user can change their own files, and so lift any
> restriction written there. Put restrictions that users must not lift into the server's policies.

With the [public key subsystem](extensibility.md), a client can list and change these keys:

- Keys are added to the library's file only. A removal takes the key out of both files.
- A login by a key or certificate that expires cannot use the subsystem.
- A key that `.ssh/authorized_keys` names only in expired or rejected lines is not added again. A commented-out line does
  not count, so commenting a key out does not stop it from being added.

### Accounts with user id 0

Root and every other account with user id 0 logs in only when all of these hold:

- `SshServerOptions.AllowAdministratorLogin` is set.
- The account is named in `PrivilegedAccounts`.
- It proved itself by a key or by Kerberos. A password never does.

The keys of a named account are read by a process that runs as root, and its programs run as root.

### What a server with accounts refuses

A login without proof is refused and logged, even where an authentication requirement sets `AllowsNone`.

The server does not start with a channel, request or global request handler, a subsystem, or a forwarding connector or
listener that does not work through the session of the user (`ISshUserScoped`).

## What sessions get

Shells are the shell of the account, and a command runs through it with `-c`. A program starts in the home folder, or in
`/` where there is none. The shell is not a login shell and reads no profile. `SshTerminalOptions.ShellPath` and
`InheritedVariables` are not used.

The environment is built from nothing: a fixed `PATH`, the variables PAM sets, those of the session, then `HOME`, `USER`,
`LOGNAME` and `SHELL` of the account. A client cannot set `PATH`, these names, or variables that change what a program
loads before it runs, such as `LD_PRELOAD`.

[SFTP](sftp.md) shows the whole file system as the account sees it, starting in the home folder. The path policies,
approval, bandwidth limits and audit of the server apply. A file system provider of your own stops the start. A quota of
the server needs a quota ledger of yours, since the built-in one counts a whole folder; otherwise use the quotas of the
operating system.

[Forwarding](tunnels.md) opens its connections and sockets in the process of the account, on what the server's policies
allowed. So the system refuses what the account may not do, such as listening on a port below 1024.

X11 forwarding needs `xauth` on a Linux server, at `/usr/bin`, `/bin` or `/usr/X11R6/bin`, or where the X11 setting
`XauthPath` says. The authority file of a session is in a folder below the temporary folder that only the account can
read. A process of an account that is killed leaves that folder behind.

The port of a forwarded display stays bound until the login ends, also after its session, and closes what connects to it:
programs may still have the display, and nobody else must be able to listen there. The login releases the port after
ending its programs. A program that outlives the login keeps `DISPLAY`, and whoever listens on that port later is taken for
its display. A login gets at most 16 displays. ⚠️ There are 1000 display numbers for the machine, and the logins of one
account are not counted together: about 63 logins that each use all 16 hold them all until they end.

## Stop, restart and upgrade

Nothing survives a restart. Stopping the server disconnects the connections and ends the programs of their accounts,
sessions held for [resume](operations.md) included. Their secrets are in memory only.

- Allow at least a minute before the service manager kills what is left. A PAM helper that is killed cannot close its PAM
  session.
- To upgrade, stop the server, replace the files and start it again. The server starts its program from disk for each
  connection and refuses one of another build, so files replaced under a running server make new connections fail.

## Cleanup of programs

The end of a connection ends the programs of its account. These limits remain:

- A program that starts a session of its own, or changes its account, is out of reach, such as a daemon started through
  sudo.
- When the process of the account is killed or does not end, what runs as that account is killed for at most 3 seconds. A
  program that starts processes faster than that can outlast it.
- The server makes no control group. For limits on processes and memory per account, use `pam_limits`.

## Limits

### Number of connections

| Limit | Default |
|---|---|
| Connections of one account that are logged in | 64 (`MaximumConnectionsPerAccount`) |
| Network processes, logged in or not | 512, not configurable |
| Key readers at once, in all and for one account | 16 and 4 (`MaximumKeyReaders`, `MaximumKeyReadersPerAccount`) |
| Time to read the login keys | 10 seconds (`KeyReadTimeout`) |

A login or connection over the first two limits is refused. A lookup waits for a free key reader, within the time to
read.

### Name service and key lookups

- At most 16 questions to the account database run at once (`MaximumAccountLookups`), and each holds its place until the
  name service answers. A name service that hangs therefore blocks every login once those places are taken.
- Keys are read before a login, so anyone who knows an account name can occupy its 4 key readers and delay its logins. A
  file system that does not answer keeps a reader occupied until it does.
- A name without an account is made to cost what an account costs, but the time the system takes to find an account and
  its groups differs. With accounts of a domain, a client may tell by timing which names exist.
- Accounts of a directory service are found through the system's name service. Password, key and GSSAPI logins of domain
  accounts have been tried with sssd against a Samba domain controller, not against a Microsoft domain.

### Isolation of the network processes

All network processes run as `goldbull-ssh`. They cannot read one another's memory, but one that a client has taken over
can send signals to the others and so end other connections. They have no `chroot`, seccomp filter or network namespace.

## Differences from a server without accounts

- The server needs root and checks the system before it starts.
- Passwords go to PAM, keys come from home folders, and `AllowsNone` does not apply.
- Shells run as the account, with its shell and an environment of their own.
- Handlers, subsystems and forwarding have to work through the session of the user.
- The server takes a connected socket, or a connection on a front end feed. Another carrier is refused unless
  `SshServerOptions.PumpInProcessCarriers` is set, and a server with [carrier layers](carriers.md), such as TLS, does not
  start without it. With that setting they run in the server's process, as root.
- On a front end feed the server does not know the client's address: a key with a `from` restriction is refused, a server
  with a list of allowed or denied networks refuses every feed connection, and limits per address count nothing.
- `ISshCarrierServer` takes a socket carrier only, and the connection it returns opens no channel.
- An extension of the identification string stops the start.
- A session channel handler of your own that hosts sessions is not kept for resume.
- A password, or a password and its replacement, of more than 256 KiB ends the connection.
- Channels and sessions are measured by the network process, and marked `ssh.reported` in
  [telemetry](telemetry.md). The audit trail does not rest on what it reports.

A network process that cannot be started, or ends unexpectedly, closes its connection and is audited as
`network-process-failed` or `network-process-ended`. A connection is never served in the server's process instead.

The [command-line tool](cli.md) can run such a server from a configuration file.

## Windows

The two calls of [the program](#write-the-program) are the same on Windows. The server runs as SYSTEM and starts further
processes of its own program:

| Process | Runs as | Does |
|---|---|---|
| Network process, one per connection | `LocalService`, restricted and at low integrity | reads and writes what the client sends |
| Key reader, one per key lookup or change | the user | reads or changes the login keys of one account |
| Process of the account, one per login | the user, with the profile loaded | runs shells and commands, opens files, forwarding sockets and the agent pipe |

The server checks passwords and the state of accounts itself, so there is no PAM helper, PAM service file or service
account to set up. `ServiceAccount` is not used.

### Set up Windows

- Run the server as SYSTEM (`LocalSystem`), for example as a service or a scheduled task.
- The program, every file of its folder and of the .NET runtime may be owned, changed or replaced by SYSTEM, the
  administrators and `TrustedInstaller` alone, and nobody else may replace a folder above them. Junctions and symbolic
  links are followed and checked too. The server does not start otherwise.
- Add each host key with `AddHostKeyFile`, so that the start covers its file: nobody but those three may own, read or
  change it. A key that you read yourself and add with `AddHostKey` is not checked.
- `LocalService` and every account that logs in have to be able to read the program's folder and the runtime.
  A folder below `Program Files` gives both. The start check does not tell whether the accounts can.

> [!WARNING]
> Keep secrets out of the program's folder. Everybody who logs in can read it, and so can a network process that a client
> has taken over: such a process can read whatever `LocalService` and its groups, such as `Users` and `Everyone`, can read.
> Deny `LocalService` reading of secrets the server does not check.

### Windows account names

| Client sends | Account |
|---|---|
| `name` or `.\name` | of this computer only, never of a domain |
| `COMPUTER\name` | of this computer |
| `DOMAIN\name` | of the domain |
| `name@domain` | of a domain, by its user principal name |

Only user accounts are found, not groups or computer accounts. Whatever the client typed, the session has the name the
system gives the account: `name` for a local one, `DOMAIN\name` for one of a domain. Write rules and `PrivilegedAccounts`
in that form; an allow rule compares names with case.

`SshAccount.Groups` holds the local groups of an account, those held through other groups included, and no domain groups.

### Windows logins

- Passwords are checked by Windows, and the login has a network logon with that password. Its programs reach network
  shares as the user.
- A login by key or certificate gets a logon without a password (service for user). **It has no access to network
  shares** or other network resources that need the user's credentials. A GSSAPI login gets the same kind of logon.
- A disabled, locked or expired account and an expired password are refused, whatever proved who the user is. The server
  asks the account database for every login, for a domain account a domain controller. When the account cannot be asked
  about, the login is refused. The computer account needs the right to read the account on the controller.
- A password cannot be changed over SSH.
- At most 3 refused or running password checks of one account reach Windows within 30 minutes, so that guessing through
  the server stays below the usual lockout thresholds. Password logins of the account are refused meanwhile, so anybody
  who knows the name can hold them off; key logins still work. The bound is fixed, kept in memory and forgotten by a
  restart. It does not protect an account from a lockout threshold of 3 or less, or from wrong passwords tried elsewhere.
- A name without an account is refused without a logon or a file read, so a client may tell by timing which names exist.

### Windows login keys

The two files are the same as on Linux, below the profile folder: `.goldbull-ssh\authorized_keys.json` and
`.ssh\authorized_keys`. The shared file for administrators that other servers keep below `ProgramData` is not read.

- The account needs a profile folder on a local drive. Windows makes it when the account first signs in to the computer,
  or first logs in to this server by password. Until then it has no keys.
- The profile folder, every folder below it and the file have to belong to the account, SYSTEM or the administrators,
  and nobody else may be allowed to write them. No folder or file on the way may be a junction or other reparse point.
  A file has at most 1 MiB.
- Options in these files restrict a client that has a key, not the user who owns the files: **a user can lift any key
  option by editing their own files**.
- The publickey subsystem changes the files as the account. A file the account does not own is read but not replaced,
  also when an administrator wrote it, so its keys cannot be removed that way. A new file is readable by the account and
  SYSTEM only.

### Windows administrators

A member of the local administrators, directly or through a group such as `Domain Admins`, logs in only when all of these
hold:

- `SshServerOptions.AllowAdministratorLogin` is set. A name `Administrator` counts as an administrator in any domain.
- `PrivilegedAccounts` names the account.
- It proved itself by a key or by Kerberos. A password never does, also together with a key.

Its programs run with a restricted token: the administrators group only denies, no privilege but passing through folders
is left, and the integrity level is at most medium. **Only the administrators are limited this way.** Members of other
groups with rights over the system, such as `Backup Operators`, log in as any user does, with what their group gives.

### What Windows sessions get

- Shells and commands run in `cmd.exe`, or in `SshTerminalOptions.ShellPath`, under the account's token with its profile
  loaded. They start in the profile folder. A profile that cannot be loaded, or a temporary profile loaded in its place,
  refuses the session.
- The environment is that which Windows gives for the account, then the variables of the session. A client cannot set
  names that say who the user is or where programs are found, or that change what a program loads.
- Each login has its own window station and desktop.
- [SFTP](sftp.md) shows the profile folder as `/`, and nothing outside it. A link that leads out of it is not followed.
  The policies, approval, bandwidth limits and audit of the server apply.
- [TCP and agent forwarding](tunnels.md) work. **Windows lets every account listen on every port**, also below 1024, so
  bound listeners with your forwarding policy. The agent pipe admits the account only and no client over the network.
- [X11 forwarding](tunnels.md#x11) works and needs no `xauth`: the server writes the authority file, which admits the
  account and the system only, and ignores `XauthPath`. The display takes connections from processes of the account
  only. So an X program whose connection another account relays, such as one inside a container or a Linux subsystem, or
  one started as a different user, is refused.
- The publickey subsystem and [session resume](operations.md) work.

The end of a connection ends every program the login started, and the profile is unloaded once none runs. What the system
runs on a program's behalf, such as a service or a scheduled task, is not ended. A profile stays loaded when the server's
process dies, until the system unloads it.

### Windows limits

- [The limits on connections](#number-of-connections) and on key readers apply. `MaximumPamHelpers` and
  `MaximumPamHelpersPerSource` bound the Windows password checks that run at once.
- An account can turn an empty folder of its own into a junction while SFTP uses it. That takes another program of the
  account, or of who may write the folder, and reaches only what the account may reach.
- A network process cannot open another one, unlike on Linux. It runs no carrier layer, so TLS ends in a
  [front end](#differences-from-a-server-without-accounts) or, with `PumpInProcessCarriers`, in the server's process.
- The `serve` command of the [command-line tool](cli.md) takes accounts on Linux only.
