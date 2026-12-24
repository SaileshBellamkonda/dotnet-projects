# GoldBull.Ssh.Resume

Keeps the programs of an SSH session running across a network loss, the client half.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Resume
```

## Use

`AddSessionResume` enables it on a client. It works only with a server that uses `GoldBull.Ssh.Resume.Server`: it is our
own design.

## Documentation

[SSH guide: operations](https://saileshbellamkonda.github.io/dotnet-projects/ssh/operations.html)
