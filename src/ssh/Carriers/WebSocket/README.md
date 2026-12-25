# GoldBull.Ssh.Carriers.WebSocket

Runs SSH inside a WebSocket, for networks that pass HTTP or HTTPS only.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Carriers.WebSocket
```

## Use

A client uses `SshWebSocketCarrierConnector`, and a server hands an accepted WebSocket to `SshWebSocketCarrier`. The
mapping is our own design.

## Documentation

[SSH guide: carriers](https://saileshbellamkonda.github.io/dotnet-projects/ssh/carriers.html)
