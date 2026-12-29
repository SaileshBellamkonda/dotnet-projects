# GoldBull.Ssh.Tunnels.X11

X11 forwarding over SSH sessions.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Tunnels.X11
```

## Use

`AddX11Forwarding` adds it to a server and `RequestX11ForwardingAsync` to a session channel. A display reached by TCP
has no peer check, and no X authority file is read or written.

## Documentation

[SSH guide: tunnels](https://saileshbellamkonda.github.io/dotnet-projects/ssh/tunnels.html)
