# GoldBull.Ssh.Sftp.Client

An SFTP client over an SSH connection, with file and folder transfers.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH001`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Sftp.Client
```

## Use

`SshSftpClientFactory` opens a client on a connection, and `AddSftpClient` adds the factory to a client. SFTP is off
until `Enabled` is set.

## Documentation

[SSH guide: SFTP over SSH](https://saileshbellamkonda.github.io/dotnet-projects/ssh/sftp.html)
