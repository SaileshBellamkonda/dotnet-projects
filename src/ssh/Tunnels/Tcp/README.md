# GoldBull.Ssh.Tunnels.Tcp

Local and remote TCP forwarding and jump hosts over SSH.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Tunnels.Tcp
```

## Use

`AddTcpForwarding` adds it on each side. A connection then has `ForwardLocalTcpAsync`, `ForwardRemoteTcpAsync` and
`OpenTcpConnectionAsync`, and a client `ConnectThroughAsync`.

## Documentation

[SSH guide: tunnels](https://saileshbellamkonda.github.io/dotnet-projects/ssh/tunnels.html)
