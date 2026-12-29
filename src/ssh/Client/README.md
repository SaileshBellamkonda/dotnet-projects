# GoldBull.Ssh.Client

An SSH-2 client with host key verification, connection pooling and reconnect.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Client
```

## Use

`AddSshClient` registers `ISshClient`, `ISshSessionClient` and `ISshConnectionPool`. With no known-hosts store it
refuses every host key.

## Documentation

[SSH guide: client connections](https://saileshbellamkonda.github.io/dotnet-projects/ssh/client.html)
