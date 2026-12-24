# SFTP over SSH

`Ssh.Sftp.Client` and `Ssh.Sftp.Server` transfer files over an SSH connection. `Ssh.Sftp.Abstractions` holds the
contracts and `Ssh.Sftp.Protocol` the packets. The packages are not published yet. File transfer is off until it is
enabled, on a client and on a server.

## Client

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true });
await using ISshSftpClient client = await factory.OpenAsync(connection, cancellationToken);

await client.DownloadDirectoryAsync("/srv/reports", localPath, options: null, progress: null, cancellationToken);
#pragma warning restore GBSSH001
```

A client built with `AddSshClient` can add the factory with `AddSftpClient`. What a server sends, names included, is
untrusted.

## Server

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
server.ConfigureChannels(channels =>
{
    channels.AddSftpServer("my-app", options => options.Enabled = true);
    channels.UseSftpLocalFileSystem("my-app", "/srv/files");
});
#pragma warning restore GBSSH001
```

The subsystem runs only when `Enabled` is set and a file system is registered. Every path a client names is resolved by
the file system and then put to the path policies. `UseSftpFileSystem` takes a provider of your own, and
`AddSftpExtension` and `RemoveSftpExtension` change the extensions. `UseSftpQuotaLedger` and `UseSftpBandwidthLimiter`
replace the built-in quota counting and bandwidth limit.

## Experimental status

SFTP is specified by Internet-Drafts only, so every `Ssh.Sftp` assembly is marked experimental as a whole, with the
diagnostic id `GBSSH001`. Code that uses one of their types gets that id as a compile error. To accept that the API can
still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
// Code that uses the SFTP types.
#pragma warning restore GBSSH001
```

## Symbolic links

draft-ietf-secsh-filexfer-02 section 6.10 asks for a symbolic link with the path of the link first and the path of its
target second, and that is what our client sends and our server reads. Some peers take them the other way round: the
link then comes out reversed, or the request fails because a file of that name is already there.

`SwapSymbolicLinkPaths`, off by default, swaps the two. Each end has its own:

| Setting | Set it when |
|---------|-------------|
| `SshSftpClientOptions.SwapSymbolicLinkPaths` | the server you connect to expects the target first |
| `SshSftpServerOptions.SwapSymbolicLinkPaths` | the clients that connect to you send the target first; it holds for all of them |

It does not change what `CreateSymbolicLinkAsync` or a file system takes: the link and then the target. It applies to
versions 3 to 5. Version 6 makes links with another request, which it leaves alone.

## Path rules

An access policy, added with `AddAccessPolicy`, says which paths of the file service a user can use. A path rule of the
policy can name the operations it is for; with none it is for all of them.

`Write` is changing a file that is already there. Making a file, a folder or a link, and renaming something into a
folder, are `Create`. A rule that lists only `Write` therefore covers neither `mkdir` nor a rename into the folder: a
deny rule for `Write` alone leaves them to the other rules, and an allow rule for `Write` alone does not permit them.
List `Create` too, and `Delete` for removing or moving something away.
