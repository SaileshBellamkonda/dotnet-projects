# GoldBull.Ssh.Server.Accounts

Operating system accounts for an SSH server: names resolved by the system, login keys read as the user from the home
folder, and shells and commands run as the logged-in account. Linux only for now; file transfer and forwarding are not
there yet.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Server.Accounts
```

## Use

`UseOperatingSystemAccounts` makes a server take its users from the operating system. PAM checks their passwords and
accounts with the service `goldbull-ssh`, whose file in `/etc/pam.d` has to exist. PAM is the library `libpam.so.0` of
the system; it is not distributed with this package.

Such a server is separated and runs as root. Shells and commands run in a process of the account: register the terminal
handler (`UseTerminalHandler`) both for the server and in the callback given to `SshServerProcess.TryRunChildAsync`.
A subsystem, channel or request handler or forwarding that does not work through the session of the user stops the
start.

The end of a connection ends the programs of its account. A program that runs as another real user, such as a daemon
that was started through sudo, can outlive it, and stopping such a program is up to whoever allowed it to start.

## Documentation

[SSH guide](https://saileshbellamkonda.github.io/dotnet-projects/ssh/index.html)
