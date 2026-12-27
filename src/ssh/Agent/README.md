# GoldBull.Ssh.Agent

The SSH agent protocol and agent forwarding.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Agent
```

## Use

`SshAgentClient` talks to an agent over a Unix socket or a Windows named pipe, and `AddAgentForwarding` adds forwarding.

The server's separated mode has run on Windows in CI only, and an application cannot turn it on there.

## Documentation

[SSH guide: keys and identity](https://saileshbellamkonda.github.io/dotnet-projects/ssh/identity.html)
