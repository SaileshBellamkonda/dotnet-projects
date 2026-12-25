# GoldBull.Ssh.Sftp.Server

The SFTP subsystem of an SSH server, with a local file system, quotas and bandwidth limits.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH001`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Sftp.Server
```

## Use

`AddSftpServer` and `UseSftpFileSystem` add it. It runs only when `Enabled` is set and a file system is registered.

## Documentation

[SSH guide: SFTP over SSH](https://saileshbellamkonda.github.io/dotnet-projects/ssh/sftp.html)
