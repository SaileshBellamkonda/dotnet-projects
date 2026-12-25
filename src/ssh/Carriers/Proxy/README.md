# GoldBull.Ssh.Carriers.Proxy

Reaches SSH servers through a SOCKS5 or HTTP CONNECT proxy.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Carriers.Proxy
```

## Use

Select `SshSocks5CarrierConnector` or `SshHttpConnectCarrierConnector` with `UseCarrierConnector`. A failing proxy fails
the connect.

## Documentation

[SSH guide: carriers](https://saileshbellamkonda.github.io/dotnet-projects/ssh/carriers.html)
