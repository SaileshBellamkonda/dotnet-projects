# GoldBull.Ssh.Server.Accounts

Operating system accounts for an SSH server: names resolved by the system, login keys read as the user from the home
folder, and shells, commands, SFTP and forwarding run as the logged-in account. Linux and Windows are served; Windows
support is new and has not been tried on a domain.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Server.Accounts
```

## Use

`UseOperatingSystemAccounts` makes a server take its users from the operating system. On Linux, PAM checks their
passwords and accounts with the service `goldbull-ssh`, whose file in `/etc/pam.d` has to exist. PAM is the library
`libpam.so.0` of the system; it is not distributed with this package. On Windows, the system checks them.

Such a server is separated and runs as root, or as SYSTEM on Windows. Shells and commands run in a process of the account: register the terminal
handler (`UseTerminalHandler`) both for the server and in the callback given to `SshServerProcess.TryRunChildAsync`.
A subsystem, channel or request handler or forwarding that does not work through the session of the user stops the
start.

SFTP (`AddSftpServer`, also registered in the callback given to `SshServerProcess.TryRunChildAsync`) shows on Linux the
whole file system as the account sees it, starting in the home folder, and on Windows the profile folder of the account
as `/`. The path policies, approval, quota, bandwidth limits and
audit of the server apply. A file system provider of the host stops the start, and so does a quota without a quota ledger
of the host, since the built-in one counts a whole folder.

TCP, agent and X11 forwarding have their sockets in the process of the account, on exactly what the server's policies
judged; register them both for the server and in the callback given to `SshServerProcess.TryRunChildAsync`. So the system
refuses what the account may not do, such as a port below 1024 on Linux; Windows lets every account listen on every port. A forwarding connector or listener factory without
`ISshUserScoped` stops the start.

On a Linux server X11 forwarding needs the program `xauth`, at `/usr/bin`, `/bin` or `/usr/X11R6/bin`, or where the X11
setting `XauthPath` says; no search path is used, and without `xauth` the request is refused. A Windows server writes the
authority file itself. The process of the account writes the cookie of the client's request into an authority file of
the session, in a folder only the account can read, and the programs get `DISPLAY` and `XAUTHORITY`; the file ends with
the session. The port of the display stays bound until the login has ended its programs and closes what connects to it; a
program that outlives the login keeps `DISPLAY`. A login gets at most 16 displays, of the 1000 of the machine; the logins
of one account are not counted together. A connection to the display is taken only once it presented the cookie, and on Windows only from a
process of the account. A process of an account that is killed leaves the folder of its authority file behind in the
temporary folder; only that account can read it.

The end of a connection ends the programs of its account. A program that runs as another real user, such as a daemon
that was started through sudo, can outlive it, and stopping such a program is up to whoever allowed it to start.

## Documentation

[SSH server with operating system accounts](https://saileshbellamkonda.github.io/dotnet-projects/ssh/accounts.html)
