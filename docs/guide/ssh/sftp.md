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

### A folder for each user

One folder served to every user is the default form. For a folder of each user's own, give a function from the user name
to a full path of an existing folder:

```csharp
channels.UseSftpLocalFileSystem("my-app", userName => folders[userName]);
```

It is asked for each session. A user name can hold path separators and `..`, so look it up, or check it against the names
you accept, rather than putting it into a path as it is.

A quota (`MaximumBytesPerUser`, `MaximumFilesPerUser`) counts everything the served folder holds. Where users share a
folder, what any of them puts there counts against each of them; with a folder for each, a user's count holds their own
files only.

### Bandwidth limits

`MaximumBytesPerSecondPerSession` and `MaximumBytesPerSecondPerUser` delay requests. Besides reads and writes they cover
the copies and checksums the server makes (`copy-file`, `copy-data`, `check-file`): a checksum counts the bytes it
reads, a copy the bytes it reads and the bytes it writes. Such a request is answered only when all of it is through, so
on a large file a low limit makes it slow, and the session answers nothing sent after it until then.

## Middleware

[Middleware](extensibility.md#middleware) over `SshSftpMiddlewareContext` (server) or `SshSftpClientMiddlewareContext`
(client) can refuse file operations. Both are experimental, and need the SFTP server or client to be added.

- A server asks them about each use of a path that the path rules allow, so one request can ask more than once.
- A client asks them once for each operation, and once for a whole file transfer, before anything is sent.
- Reads, writes and close on an open file are not asked.
- ⚠️ In a folder upload, a refused final rename leaves the `.partial` file on the server.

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

A path that backs out of a folder with `..` needs leave to read the attributes of that folder, so that a path through a
denied folder is refused whatever it names there. This holds for the `..` in the target of a symbolic link too, with the
built-in file system. With a file system of your own it holds for the `..` the client writes; what your file system
follows while it resolves a path is its own to judge. The policies, and the audit trail, see these as further requests
for `ReadAttributes`.

### Known gaps

- A file or folder that is already open stays allowed under the path it was opened by. Renaming it, or a folder above
  it, does not change what its handle may do.
- With a quota, a write that does not return, as on a stalled network drive, delays the truncations of the same user.
- A folder the server cannot list is not counted in a quota.
