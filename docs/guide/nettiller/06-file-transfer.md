# NetTiller — File transfer

## 6. File transfer

`INetTillerClient.TransferFileAsync(target, FileTransferRequest, ct)` copies one file to or from a device over SCP and
returns a `FileTransferResult`. It is one client operation of kind `DeviceOperationKind.TransferFile` (operation
filters, a lease, the span `nettiller.file.transfer`; an outcome `transfer` on a failure), and it never uses the session
pool.

```csharp
FileTransferResult upload = await client.TransferFileAsync(
    target,
    new FileTransferRequest
    {
        Direction = FileTransferDirection.Put,
        RemotePath = "/var/tmp/app.conf",
        Content = bytes,
    },
    ct);

FileTransferResult download = await client.TransferFileAsync(
    target,
    new FileTransferRequest
    {
        Direction = FileTransferDirection.Get,
        RemotePath = "flash:/image.bin",
        LocalPath = "images/image.bin",
        Overwrite = true,
    },
    ct);
```

| `FileTransferRequest` member | Default | Meaning |
|---|---|---|
| `Direction` | `Put` | `Put` (upload) or `Get` (download). |
| `RemotePath` | required | Path on the device, in the syntax of the platform (`/var/tmp/x`, `flash:/x.bin`). Validated per platform before it reaches a command. |
| `LocalPath` | `null` | Path confined to `NetTillerOptions.FileTransferRoot` (relative to it, or absolute and inside it). |
| `Content` | `null` | `ReadOnlyMemory<byte>?` for an upload from memory (needs no transfer root). |
| `FileSystem` | `null` | Device file system (for example `flash:`). When it is set, a `RemotePath` that already starts with it is cut to the part behind it and any other text is the path within it. When it is `null` it is taken from the path, from the platform default (`/var/tmp` for Linux, for a relative path), or detected from `dir` on IOS. |
| `Overwrite` | `false` | Allow replacing an existing destination. |
| `VerifyHash` | `true` | Verify the transferred file's hash on the device. |

| `FileTransferResult` member | Meaning |
|---|---|
| `BytesTransferred` | The bytes that moved; `0` for a skipped transfer. |
| `Sha256` | Always the upper-case SHA-256 of the content, whatever the device uses to verify. |
| `Verified` | The device-side hash matched (or the destination already matched, for a skip). `false` with `VerifyHash` off. |
| `Skipped` | Nothing moved because the destination already holds the same content. |
| `Duration` | Wall-clock time of the transfer. |

**Shape rules.** An upload names exactly one of `LocalPath` and `Content`; a download needs `LocalPath` and no
`Content`; the direction must be defined and `RemotePath` not blank. A violation is an `ArgumentException` before any
connection is opened (the workflow file steps check the same shape first and answer `[NT:Unsupported]`), and
`Overwrite` never relaxes it. `Content` is nullable: `null` means "no content", while a present but empty value uploads
an empty file. Assigning a `null` `byte[]` yields an *empty, present* value, so code that maps an optional payload must
assign `null` explicitly (the file-upload step does).

**Pre-flight.** A request that can never succeed fails before the credentials are looked up, a slot is taken or a
connection is opened: the shape, a session protocol that has no file channel (`DeviceUnsupportedException`: the descriptor of
the protocol says `SupportsFileChannel = false`, which Telnet does, whether or not the Telnet transport is switched on; the
text is "File transfer is not supported over the session protocol of this credential domain, which has no file channel.
Select a protocol that carries one with the matching Use...Protocol verb."), a platform without file transfer
(`DeviceUnsupportedException`), a remote path or file system the platform refuses, a local path outside the transfer root,
a directory as the local file, a missing upload source, and a missing directory for a download (`DeviceFileTransferException`).

**Platforms.** Only the device types whose description names a file-transfer command set that the driver registry
holds: `cisco_ios`, `cisco_xe` and `cisco_ioswlc` (added with `AddCiscoIosDriver`, `NetTiller.Drivers.Cisco`) and
`linux` (added with `AddLinuxDriver`, `NetTiller.Drivers.Linux`). Any other device type fails with
`DeviceUnsupportedException` (the same message when the description names no command set and when it names one nobody
registered). `NetTiller.Core` ships **no** command set: `AddNetTiller()` alone transfers nothing, the two sets `linux`
and `cisco_ios` come with those vendor verbs, and a host adds more, see **A command set for another platform** below.

| | `linux` | `cisco_ios`, `cisco_xe`, `cisco_ioswlc` |
|---|---|---|
| File system | default `/var/tmp` for a relative path; an absolute path has none | detected from the banner of one `dir`, which fails when the device rejects it (needs enable mode, which the client enters when a secret is configured; without it the detection fails before any command) unless the path names one (`flash:/x`) |
| Device hash | `sha256sum` (SHA-256) | `verify /md5` (MD5; `Sha256` of the result is still the SHA-256 of the content) |
| Free space | `df -Pk` of the file system or the parent directory | `dir <file system>`: the `(<n> bytes free)` of its summary line; a listing without that form is unreadable |
| Existence, size | fixed `sh -c` scripts and `wc -c` | `dir <path>` |
| Remote path rules | control characters refused; a file system must be absolute; **no backslash** anywhere in the path | white space, control characters and `* ? \| ; & $ ' " < > ! \` and the backquote are refused; a file system looks like `flash:` or `flash:/images` |
| Upload | staged (below) | not staged: the file is sent straight to its name |
| Connection | the exec channel of the shell connection, one slot | a second connection without a shell, two slots |
| Needs on the device | `sh`, `test`, `mkdir`, `mv`, `rmdir`, `rm`, `stat`, `chmod`, `wc`, `df`, `sha256sum`, an `scp` server | `ip scp server enable`; `dir` and `verify /md5` for the checks (`delete /force` is used by the cleanup) |

On the IOS family the replies to `dir <path>` are read as text. The file is missing only when the whole reply is
`%Error opening <path> (No such file or directory)`, and present only when the reply is a listing (a `Directory of`
banner) with a row that carries the name of the file; every other reply is a `DeviceFileTransferException`, so a
refused command never lets an upload replace a file. A path that names no file is refused before any command.
A device may name the file system in its reply otherwise than the request did (IOS XE answers for `flash:` with
`bootflash:`, and may leave out the slash after the colon): the report of a missing file and the digest of
`verify /md5` count when the path behind the file system is the same.

On Linux, the commands that decide or change something (existence, creating the staging directory, the permission step,
the move, the deletes) run as fixed `sh -c` scripts with the paths as positional parameters, so the login shell of the
account never interprets them; every other path is single-quoted. No result compares a file name printed by the device,
because the shell quotes special names on a terminal: existence, the staging directory, the permission step and the move
print a fixed marker that must be one whole output line, and the size and the hash are read from standard input. For the
existence check, the staging directory and the move, a reply that holds no marker (a shell that did not run the script)
is a `DeviceFileTransferException`, never "the file is missing". POSIX shells and fish read the quoted words the same
way (the fish reading is reasoned about, not run against fish); csh and tcsh are not supported (they expand `!` inside
single quotes, and their prompt is not the one the Linux driver detects).

**Connection model.** A transfer needs a shell, for the commands that check, stage, verify and move, and a file channel,
for the bytes. The platform description decides (`PlatformDescriptor.SupportsMultipleChannels`):

- **A platform that accepts further channels on the connection of its shell** (`linux`): the file channel is an exec
  channel of that connection (`scp -t` to receive, `scp -f` to send), so the transfer holds **one** device slot.
- **A platform that does not** (the IOS family): the client takes **two** slots together (or none, within
  `SessionAcquireTimeout`, so two transfers can never hold one slot each and wait for the other's) and opens a second
  connection for the file channel. That connection is authenticated like the shell (same credentials, host-key policy,
  per-endpoint pins and jump host) and opens **no shell**, because the shell would take the only channel the device
  offers. With `MaxConcurrentSessionsPerDevice` smaller than two the transfer runs with the slots there are (the lease
  is clamped) and the device sees two connections; that is logged at Debug level (`FileSecondConnectionNotCounted`,
  event 4001), and the device must accept both connections either way.
- **A session factory other than the default** (a test double, a replacement registered by the application) cannot open
  a connection without a shell: the transfer then opens a second full session for the file channel, and the client logs
  Warning event 4002 (`FileSecondSessionFallback`) once per client. A device that accepts one channel per connection can
  refuse the file channel on it; use the default session factory for such devices.

The SCP codec is part of `NetTiller.Protocol.Ssh`: `UseSshProtocol` registers it as the `IFileTransferProvider` named `scp`
(`IDeviceCapabilityProvider<IFileTransferProvider>`). In a domain that did not select SSH a transfer fails with
`DeviceUnsupportedException` ("The connection to this device offers no file channel. Select a protocol that provides one with the matching Use...Protocol verb."). A protocol package can supply another byte mover
through the same capability; the first provider that offers a channel for the connection wins, in registration order.
The codec speaks the SCP protocol itself over the exec channel, in 32 KiB blocks, never buffers a whole file, and
accepts one regular file only (a directory, a second file, a header it does not understand and a path that starts with a
dash or holds a control character are refused). A path is quoted as one word for a POSIX shell when it needs it (a
single quote is written as `'\''`); the Linux rule against a backslash exists because fish reads a backslash inside
single quotes as an escape.

**Flow.** The commands run on the shell, the bytes on the file channel.

1. **Upload.** The local source is opened first, so one that cannot be read leaves the device alone. Check whether the
   destination exists. If it exists and `VerifyHash` is on, hash the source (one pass,
   nothing is buffered) and the destination and compare: equal means nothing is transferred and the result is `Skipped`,
   `Verified`, 0 bytes. Otherwise an existing destination is refused unless `Overwrite`. Check the free space (it must
   be greater than the size of the file). Stage the upload where the platform stages. Send the bytes while hashing them
   (a source that changes while it is sent is refused). With `VerifyHash` on, hash the file on the device and compare it
   with the hash of the bytes sent. Move a staged file into place.
2. **Download.** The file must exist on the device; its size and, when verified, its hash are read there. A local file
   that is already there is hashed and compared the same way as an upload's destination (skip, or refuse unless
   `Overwrite`). The local free space is checked when it can be determined. The bytes go to a temporary
   `.nettiller-<guid>.part` file in the directory of the destination, never more than the size the device reported, are
   hashed while they are written, compared with the hash of the device, and moved into place only after the hash
   matched, so an interrupted or corrupt download never replaces the destination. On Unix the `.part` file is created
   readable by its owner only (mode `0600`), and the moved file is that file, so an overwritten destination does not
   keep a wider mode of the file it replaces. On Windows the ACL of the directory applies.

**What an upload leaves on the device.** The upload never leaves a partial file at the destination where the platform
can avoid it.

- `linux` **stages** the upload: a private staging directory `.nettiller-<token>.part` is created in the destination's
  directory with `umask 077 && mkdir -m 700`, so it is `0700` from the moment it exists. The file is sent into it as
  `upload` with mode `0600`, and `mv` moves it over the destination (one rename on one file system) once the copy is
  complete and, with `VerifyHash` on, the device hashed the staged file and it matched; with `VerifyHash` off nothing
  checks the staged file, and it is moved as soon as the copy ended without an error. Then the directory is removed
  (best effort; one that stays behind is empty and private). The name holds a random GUID and `mkdir` refuses a name
  that is taken, so a directory the transfer did not create is never used or removed. A failed, cancelled or timed-out
  copy, and a hash that does not match, leave the destination untouched (with `Overwrite` the previous file survives).
- The moved file is a new file: it is owned by the SCP login, and a symbolic link at the destination is not followed:
  the file takes its place. The destination directory must be writable, and a directory at the destination is refused. A
  new file keeps the mode of the staged file, `0600`. Before the move the permission bits of the file being replaced
  (`stat -L -c %a`, masked to `0777`: setuid, setgid and sticky bits are never copied) are copied to the staged file, so
  the replaced file keeps its mode: without the copy a `0644` or `0755` file would come back as `0600`. That step is
  best effort and never fails the transfer: when the mode cannot be read the new file is restricted to its owner
  (`0600`), when it cannot be set the file keeps the mode it was created with, and either case, like a step whose answer
  the device did not print, is reported as one Warning (`FilePermissionsNotCopied`, event 4000, with
  `Outcome=Restricted`, `Failed` or `Unknown`; it names the device type and the outcome, never a path). The owner and
  group, extended attributes and ACLs of the replaced file are not carried over.
- The IOS family does **not** stage (IOS `rename` asks for confirmation and behaves differently over an existing file
  between releases and file systems; it could not be verified against a device, so a guess would fail every upload):
  the file is sent straight to its name, with mode `0644` in the SCP header. When the destination did not exist, a
  failed, cancelled, timed-out or non-matching upload deletes the partial file with `delete /force` (best effort). When
  it existed, SCP replaces it in place, the transfer cannot tell whether the device wrote anything, and the file is
  **left as it is** (possibly truncated, or written but not matching): the caller uploads again. A leftover is the
  partial file under the destination name itself, and an upload without `Overwrite` is then refused as "already
  exists" until the file is deleted. A failure of this kind is reported as a `DeviceFileTransferException` with the
  fixed message `The upload failed after it started, and the file at the destination may be incomplete or replaced.`
  and the original failure as its inner exception; its impact stays `Unknown`, because the transfer cannot tell whether
  the device wrote anything. A cancellation or a failure of the connection keeps its own type.

**Cleanup.** The cleanup of a failed upload runs on the same shell under a limit of its own,
`NetTillerOptions.FileTransferCleanupTimeout` (a static read-only property: 30 s, not configurable), because the token of
the transfer is already cancelled or expired. It never replaces the failure that caused it: a cleanup that fails or
hangs is ignored. Nothing is deleted when the second connection of a single-channel platform could not be opened (the
transfer has not started), or when the device answered that it did not create the staging directory; a file channel that
fails after the transfer has started does run the cleanup. A cancellation or the time limit
that interrupts a device command (the hash, the permission step, the move) makes the session give up on the shell and
abort its connection, so the cleanup that follows finds no connection and its failure is ignored: the leftover stays on
the device. On `linux` that is, at worst, a private staging directory with a random name next to the destination,
holding the complete or partial staged file (the destination is untouched), or an empty private directory when the
interruption comes while the directory is being created. An interruption during the move can still let the device
complete it, so the destination may hold the new content although the caller is told the transfer is cancelled or
exceeded its time limit (compared before the move with `VerifyHash` on, unverified with it off); repeating the upload
with verification then skips it as identical. A file of the transfer at the destination is never truncated. An
interruption during the byte copy leaves the shell usable, so the cleanup runs. A caller that bounds a whole transfer
from outside must allow the connect time, `FileTransferTimeout`, `SessionCloseTimeout` and the 30 s of the cleanup, or
its own timeout would replace the report of the transfer's; the workflow file steps do so (their overall timeout is the
greater of the step timeout and that sum plus `SessionAcquireTimeout`).

**Path confinement.** `FileTransferRoot` is an absolute directory (checked by the options validation) that must exist
when a local path is used. `LocalPathGuard` rejects null bytes, UNC and device paths, `..` segments, drive-relative
paths and alternate data streams, resolves every symbolic link and junction, and requires the canonical target to be
strictly below the canonical root (compared with a trailing separator, so `/data/root-evil` is not inside `/data/root`;
case-insensitive on Windows only). A `null` root refuses every local-path transfer, and `Content` uploads need no root.
It is a check-then-use guard: it cannot stop another process from swapping a directory for a link between check and open
and does not detect hard links, so keep the root on a directory only trusted principals can write.

**Timeouts.**

| Option | Default | Bounds |
|---|---|---|
| `NetTillerOptions.FileTransferTimeout` | 30 min | The whole transfer after the connection exists: the checks on the device, the copy and the verification. When it elapses the call fails with `DeviceFileTransferException` (`The file transfer exceeded its time limit.`); a caller's own cancellation surfaces as `OperationCanceledException`. |
| `NetTillerOptions.FileTransferStartTimeout` | 30 s | The wait from the `scp` command to the first byte the device answers with. A device that refuses the command and keeps the channel open sends nothing and the SSH library does not report the refusal; without this limit the caller would wait for `FileTransferTimeout`. When it elapses the transfer fails with `DeviceFileTransferException` (`The SCP upload failed. The transfer did not start in time.`, or `download`), the channel is closed, and the connections are released. It bounds the first answer only; whichever limit comes first applies, so a value above `FileTransferTimeout` has no effect. The SCP provider of `UseSshProtocol` honours it; a replacement provider is held to `FileTransferTimeout` only. |
| `NetTillerOptions.FileTransferCleanupTimeout` | 30 s | The cleanup of a failed upload (above). Fixed. |

Both configurable limits must be positive and at most `int.MaxValue` milliseconds
([section 3](03-options.md#3-options-and-validation)). The hash commands on the device run under their own read limit of 300 s. A
device that sends the first byte and then stalls is bounded by `FileTransferTimeout` only.

**Errors.** Messages are fixed text: no device output, no local path, no remote path.

| Exception | When |
|---|---|
| `ArgumentException` | The shape of the request is wrong (before any connection). |
| `DeviceUnsupportedException` | A protocol without a file channel (Telnet), platform without file transfer, no file channel registered (SSH not selected with `UseSshProtocol`). |
| `DeviceFileTransferException` | Classified as `FileTransferFailed`, retriable. A path or file system the platform refuses; a local path the guard refuses; the destination exists and the request does not allow replacing it (the remote or the local file); no room (`The device does not have enough free space for the file.`); the file is missing (`The file was not found on the device.`); a hash that does not match; the local source changes while it is sent; the SCP exchange failed (`The SCP upload failed. <reason>`, for example `The device refused the transfer.`, `The device has no SCP server.`, `The device ended the channel before the transfer started.`); the time limit elapsed. |
| `DeviceBusyException` | The slots are not free within `SessionAcquireTimeout`, or the device refuses a further channel on the connection, or the channel budget of the connection (`SshOptions.MaxConcurrentChannels`) is used up. |
| `DeviceConnectionException` and its subtypes | The shell or the file connection cannot be opened, authenticated or verified. |
| `OperationCanceledException` | The caller's token is cancelled. |

**A command set for another platform.** The device commands of a transfer (find the file system, check a file, read
its size and hash, measure the free space, stage and clean up an upload) are the abstract class
`FileTransferCommandSet` in `GoldBull.NetTiller.Core.Files`; the bytes still travel over the file channel
(`IFileTransferProvider`, a separate seam). A descriptor names its command set with `FileTransferPlatform`, and the
`DeviceDriverRegistry` holds the command sets by that name, next to the drivers, so a package or a host registers a driver
and its command set in the one `ConfigureDrivers` callback:

```csharp
public sealed class AcmeOsFileTransferCommandSet : FileTransferCommandSet
{
    public override string Name => "acme_files";   // the value of PlatformDescriptor.FileTransferPlatform

    public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

    public override string? DefaultFileSystem => "disk0:";

    // ValidateFileSystem, ValidateRemotePath, Split, Join, DetectFileSystemAsync, FileExistsAsync,
    // GetFileSizeAsync, GetFreeSpaceAsync and GetRemoteHashAsync: the device commands, written with the
    // protected helpers RunAsync, Fail, RejectControlCharacters and BaseName.
}

// The descriptor of the driver sets FileTransferPlatform = "acme_files" (and SupportsMultipleChannels).
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .Add("Contoso.Hosting", new DriverDefinition("Contoso", AcmeOsPlatform.Descriptor, static _ => new AcmeOsDriver()))
        .AddFileTransferCommandSet(new AcmeOsFileTransferCommandSet()));
```

- **The contract.** Abstract: `Name`, `HashAlgorithm`, `DefaultFileSystem` (`null` to detect it on the device),
  `ValidateFileSystem`, `ValidateRemotePath`, `Split`, `Join`, `DetectFileSystemAsync`, `FileExistsAsync`,
  `GetFileSizeAsync`, `GetFreeSpaceAsync` and `GetRemoteHashAsync`. Virtual, with defaults: `HashTimeout` (300 seconds),
  `ValidateChannelPath` (the path handed to the file channel; accepts every path that is not `null`), `DeleteFileAsync`
  (refuses with `DeviceUnsupportedException`, which the cleanup of an unstaged upload tolerates) and `StagesUploads`
  (`false`). A set that stages uploads returns `true` and overrides the four members that go with it together:
  `GetStagingPath`, `PrepareStagingAsync`, `CommitStagedFileAsync` (returns a `StagedFilePermissions`) and
  `DeleteStagedFileAsync`. `RemoteLocation`, `FileHashAlgorithm` and `StagedFilePermissions` are the public types of
  these signatures.
- **The rules of an implementation.** It runs commands on the open, prepared `DeviceSession` it is given (in the
  privileged mode when the connection has a secret) and interpolates only text it validated or quoted. A failure is a
  `DeviceFileTransferException` with a fixed message that holds no device output, path or file name, and a reply it does
  not recognize is a failure, never "the file is missing". One instance serves every transfer of every device that names
  it, possibly at the same time, so it keeps no state of a transfer. The digest of `GetRemoteHashAsync` is compared with
  the digest of the content under `HashAlgorithm`, ignoring letter case.
- **Registration.** `AddFileTransferCommandSet(set)` of the drivers scope takes an instance (nothing is
  created by type, so a trimmed or native-AOT build needs no annotation); names are case-sensitive. A set whose name is
  held with another instance, a set that a vendor package added included, is a problem of the feature log and changes
  nothing: `RemoveFileTransferCommandSet(name)` first, then add the replacement. A set goes with the last driver whose
  descriptor names it. `DeviceDriverRegistry.TryGetFileTransferCommandSet(name, out set)` is the read side. The sets follow
  the drivers: the same registry, the same `ConfigureDrivers` verbs in call order, the same rule that a registry the host
  registers itself wins ([section 14.3](14-adding-a-platform.md#143-adding-a-platform-from-a-host-application)).
  The registry the container builds starts with no set. The vendor verbs add theirs through this same public verb (so the
  feature log records the add under the owner `GoldBull.NetTiller.Core`), also when the add of the driver itself was
  refused as a problem, and the removal of the last driver that names a set is recorded under the package of that driver.
  The registry builder is internal, so a registry the host registers itself is in practice
  `DeviceDriverRegistry.Default`, used as it is (the generic platform and no command set), and the verbs are not applied
  to it.
- **What is not checked.** The registry cannot compare a descriptor with the command sets when it is built, because it
  creates drivers on demand. A descriptor that names a set nobody registered fails at the transfer, before a lease or a
  connection, with `File transfer is not supported for device type '<type>'.`; resolve the device type and call
  `TryGetFileTransferCommandSet` once in a startup check.

**Verification status.** The Linux transfer runs against a real OpenSSH server in a container (Docker test tier,
`ScpSshIntegrationTests` and `ScpShellSyntaxNamesIntegrationTests`): upload with hash verification, a repeated upload
skipped as identical, download, refusal to replace without `Overwrite`, a replaced file keeping mode `0600` and `0750`,
an overwrite in a very long directory, names with a space and a quote and names made of shell syntax, a missing
download, strict host-key verification and a jump host. The Cisco IOS command set (`dir`, `verify /md5`,
`delete /force`, `ip scp server enable`), the second connection of a single-channel device and the in-place replace of
IOS are verified against scripted devices only: no IOS device or image is available. The cleanup after a cancellation or
a time limit runs in scripted tests only, where the session survives the interruption; the abort described under
**Cleanup** is covered by scripted session tests (`DeviceSessionAbortTests`) and has not been run against a real
server. fish is reasoned about, not run, and userlands other than the one of the test container are covered by scripted
devices only. Telnet transfer is refused, never run.
