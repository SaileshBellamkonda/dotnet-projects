# GoldBull.Ssh.Server.Terminal

Shell and command handlers for an SSH server on Linux and Windows.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Server.Terminal
```

## Use

`UseTerminalHandler` runs shells and commands as processes of the server's account. The Windows side has not run on
Windows.

On Windows, starting a program with a terminal makes the server process take the interrupt key (Ctrl+C) again if it was
started with it ignored, because the program would inherit that and a client's interrupt would not reach it.

## Documentation

[SSH guide: server](https://saileshbellamkonda.github.io/dotnet-projects/ssh/server.html)
