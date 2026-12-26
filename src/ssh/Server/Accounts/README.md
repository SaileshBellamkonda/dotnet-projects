# GoldBull.Ssh.Server.Accounts

Operating system accounts for an SSH server: names resolved by the system, and login keys read as the user from the home
folder. Linux only for now, and not complete: a server that uses it does not start yet.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Server.Accounts
```

## Use

`UseOperatingSystemAccounts` makes a server take its users from the operating system. PAM checks their passwords and
accounts with the service `goldbull-ssh`, whose file in `/etc/pam.d` has to exist. PAM is the library `libpam.so.0` of
the system; it is not distributed with this package.

## Documentation

[SSH guide](https://saileshbellamkonda.github.io/dotnet-projects/ssh/index.html)
