# Session recording format

`GoldBull.Ssh.Recording` records terminal sessions of a server in a format of our own, version 1. No standard defines
it. This page says what is recorded and how the files are laid out. The requirements are in
[the operations requirements](spec/operations.md#session-recording), the cases in
[the recording cases](test-cases/recording-00001.md).

## Turning it on

```csharp
services.AddSshServer()
    .ConfigureObservability(observability => observability.AddSessionRecording("my-app", options =>
    {
        options.Enabled = true;
        options.Directory = "/var/lib/my-app/recordings";
    }));
```

| Setting of `SshRecordingOptions` | Default | Meaning |
|---|---|---|
| `Enabled` | off | sessions are recorded |
| `RecordInput` | off | what the client types is recorded too |
| `RecordUnechoedInput` | off | input typed without echo is kept as well |
| `Directory` | none | where the files go |
| `Storage` | none | an `ISshRecordingStorage` in place of the directory |
| `MaximumPartBytes` | 100 MiB | the most bytes of one file, at least 64 KiB |
| `Retention` | none | the age after which the retention step removes a recording |
| `ContinueUnrecorded` | off | a session goes on when its recording fails |

The host does not start when recording is on without a directory or a storage, with a part size or retention out of
range, or when the storage cannot be written.

## What is recorded

Shells and commands are recorded, a command forced by a key included. Subsystems such as SFTP are not. A request handler
of the application that takes the place of the `shell` or `exec` request is not recorded either. Only a server records.

A recording holds:

- everything the program sends to the client, standard error included, with no mark of the stream;
- the terminal size at the start, and each later change of it;
- the exit status or the signal that ended the program;
- the input, when `RecordInput` is set.

Data is recorded before it is sent, so slow storage holds the program back instead of losing output. The recording is
complete before the client learns that the program ended, and output after that point is refused.

Input is recorded when the program reads it. Input typed while the terminal does not echo is mostly a password, so it is
left out unless `RecordUnechoedInput` is set. The server cannot see the terminal of a program: the program tells it with
`ISshServerSession.ReportEcho`.

> [!WARNING]
> For a program that does not call `ReportEcho`, echo counts as on, and with `RecordInput` set its passwords are recorded.

When the storage fails, the recorded session ends and new sessions are refused. With `ContinueUnrecorded` the session
goes on, and an audit event says that the recording stopped. Then whoever can fill the storage can stop the recording.
A session whose command line does not fit in the header of a part is refused with either setting.

## Files

A recording is one or more part files named `<recording>-<part>.sshrec`. The recording id is the start time in UTC and
32 random hex digits, such as `20260131T120000Z-0f8e...`. The part number starts at 1 and has at least four digits. No
text from the peer is part of a name.

`SshRecordingDirectory` creates files that only the account of the process can read and write (mode `600` on Unix, an
access list with that account alone on Windows). A directory that it creates gets the same, with mode `700`; an existing
directory is left as it is. On Unix, the server logs warning 17650 at start-up when an existing directory gives group or
other accounts access, and starts anyway. On Windows the access list of an existing directory is not looked at: keeping
it to the account of the server is the host's responsibility. A file is only appended to.

## Layout

Integers are big-endian. A `string` is a `uint32` length followed by that many bytes, as in RFC 4251 section 5, and text
is UTF-8. A part is a header followed by frames.

### Header

| Field | Type | Content |
|---|---|---|
| magic | 6 bytes | the ASCII text `GBSREC` |
| version | `uint16` | 1 |
| metadata length | `uint32` | at most 1048576 |
| metadata | bytes | the fields below |
| header hash | 32 bytes | SHA-256 of all header bytes before it |

The metadata fields, in this order. A value that the session does not have is an empty string or 0.

| Field | Type |
|---|---|
| recording id | `string` |
| connection id | `string` |
| user name | `string` |
| remote endpoint | `string` |
| command | `string` |
| terminal type | `string` |
| columns | `uint32` |
| rows | `uint32` |
| start time, microseconds since 1970-01-01 UTC | `uint64` |
| part number | `uint32` |
| hash of the last frame of the part before, empty in part 1 | `string` |

The user name, command and terminal type come from the peer. Treat them as untrusted.

### Frames

| Field | Type | Content |
|---|---|---|
| length | `uint32` | the length of the body |
| body: kind | `byte` | see below |
| body: time | `uint64` | microseconds since the start of the recording |
| body: payload | bytes | depends on the kind |
| hash | 32 bytes | SHA-256 of the previous hash, the length and the body |

The previous hash of the first frame of a part is the header hash of that part.

| Kind | Value | Payload |
|---|---|---|
| output | 1 | the bytes, at most 65536 |
| input | 2 | the bytes, at most 65536 |
| resize | 3 | `uint32` columns, `uint32` rows |
| exit status | 4 | `uint32` |
| exit signal | 5 | `string` signal name without `SIG`, at most 256 bytes |
| end | 6 | `uint64` count of the frames before it, over all parts |

Only the last part has an end frame, and nothing follows it. A recording without one is incomplete: it was cut off, its
storage failed, or it is still being written. A new part starts when the next frame would pass `MaximumPartBytes`, and
output or input that does not fit is split over frames and parts.

## Reading and replaying

`SshRecordingReader` takes the parts in order. `ReadHeaderAsync` returns a verified header, `ReadAsync` returns the
frames, each after its hash is checked, and `VerifyAsync` reads a whole recording and returns its id, frame count and
last hash. A damaged recording, or one of an unknown version, raises an `SshRecordingException` whose `Fault`, `Part`
and `Position` say what is wrong and where.

`SshRecordingPlayer.PlayAsync` writes the output frames with their recorded delays:

```csharp
await using FileStream part = File.OpenRead(path);
await using Stream terminal = Console.OpenStandardOutput();
await SshRecordingPlayer.PlayAsync([part], terminal, cancellationToken: cancellationToken);
```

The bytes come out as recorded, control sequences included, so play them only into a terminal you chose for that.

## What the chain shows

The hashes show a change by anyone who does not compute them again. They are not a signature. To catch a rewritten
recording, compare it with its audit events, which have the type `recording` and the recording id as target:

| Action | When | Properties |
|---|---|---|
| `start` | the header is written; a session whose event is refused does not start | none |
| `stop` | the end frame is written | `hash` of the end frame, `frames`, `parts` |
| `fail` | the recording cannot be started or written | `error` |

The `hash` of the `stop` event must equal the one `VerifyAsync` returns. With the audit trail (`AddAuditTrail`) the
event is part of the audit chain, and a sink on another machine keeps it out of reach of whoever can change the files.

## Retention

Nothing removes recordings by itself. `SshSessionRecorder.ApplyRetentionAsync`, on the recorder of the container (keyed
by the builder name for a named server), removes the recordings whose last frame is older than `Retention`, all parts of
each together. It keeps the ones this recorder is still writing. It cannot know what another process is writing, so give
processes that share a directory a retention longer than their longest session.
