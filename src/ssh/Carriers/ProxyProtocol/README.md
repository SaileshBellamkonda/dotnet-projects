# GoldBull.Ssh.Carriers.ProxyProtocol

Reads the PROXY protocol header that a trusted relay sends to an SSH server.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Carriers.ProxyProtocol
```

## Use

Add `SshProxyProtocolCarrierLayer`, with the relays you trust, only to a listener that a relay connects to.

## Documentation

[SSH guide: carriers](https://saileshbellamkonda.github.io/dotnet-projects/ssh/carriers.html)
