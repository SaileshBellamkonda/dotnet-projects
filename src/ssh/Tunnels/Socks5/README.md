# GoldBull.Ssh.Tunnels.Socks5

Dynamic forwarding: a local SOCKS5 endpoint over an SSH connection.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Tunnels.Socks5
```

## Use

`ForwardDynamicSocks5Async` listens on loopback unless the binding says otherwise, and serves `CONNECT` only.

## Documentation

[SSH guide: tunnels](https://saileshbellamkonda.github.io/dotnet-projects/ssh/tunnels.html)
