# GoldBull.Ssh.Tunnels.HttpConnect

A local HTTP CONNECT endpoint over an SSH connection.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Tunnels.HttpConnect
```

## Use

`ForwardHttpConnectAsync` listens on loopback unless the binding says otherwise, and serves `CONNECT` only.

## Documentation

[SSH guide: tunnels](https://saileshbellamkonda.github.io/dotnet-projects/ssh/tunnels.html)
