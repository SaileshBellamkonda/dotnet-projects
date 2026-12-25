# GoldBull.Ssh.PublicKeys

The SSH publickey subsystem: users manage their authorized keys over a connection.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.PublicKeys
```

## Use

`AddPublicKeySubsystem` adds it to a server and `SshPublicKeyClient` is its client. Each operation acts on the
authenticated user only. Additions and removals, and those refused, are audit events of type `authorized-key`.

## Documentation

[SSH guide: keys and identity](https://saileshbellamkonda.github.io/dotnet-projects/ssh/identity.html)
