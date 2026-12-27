# GoldBull.Ssh.Agent

The SSH agent protocol and agent forwarding.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Agent
```

## Use

`SshAgentClient` talks to an agent over a Unix socket or a Windows named pipe, and `AddAgentForwarding` adds forwarding.

The server's separated mode compiles on Windows but has not run yet.

## Documentation

[SSH guide: keys and identity](https://saileshbellamkonda.github.io/dotnet-projects/ssh/identity.html)
