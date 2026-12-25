# GoldBull.Ssh.Server

An SSH-2 server that runs as a hosted service, with pluggable authentication and authorization.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Server
```

## Use

`AddSshServer` registers the server as an `IHostedService`. It lets nobody log in until an authorization policy allows
it.

## Documentation

[SSH guide: server](https://saileshbellamkonda.github.io/dotnet-projects/ssh/server.html)
