# GoldBull.Ssh.Protocol

The SSH-2 transport, message codecs, connection protocol and key files that the client and the server run.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Protocol
```

## Use

`AddSsh` registers what both sides share. `SshPrivateKeyFile`, `SshKnownHostsFile` and `SshAuthorizedKeysFile` read and
write key files. Applications normally reference `GoldBull.Ssh.Client` or `GoldBull.Ssh.Server`.

## Documentation

[SSH guide: keys and identity](https://saileshbellamkonda.github.io/dotnet-projects/ssh/identity.html)
