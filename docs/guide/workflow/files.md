# Working with files in a workflow

> **Scope**: the nine `Files` steps of `GoldBull.Workflow.Steps.Files`, which read, change, pack and unpack files of the
> worker below configured folders.

| Step | What it does | Result |
|---|---|---|
| `Files/Read` | Returns a small file as text or Base64 | `Content`, `ByteCount`, `Sha256` |
| `Files/Write` | Writes text or Base64 bytes to a file | `Path`, `ByteCount`, `Sha256` |
| `Files/Copy` | Copies a file | `Destination`, `AlreadyDone` |
| `Files/Move` | Moves or renames a file | `Destination`, `AlreadyDone` |
| `Files/Delete` | Deletes a file, a link or a folder | `Deleted` |
| `Files/List` | Lists a folder | `Entries`, `Truncated` |
| `Files/Hash` | Computes a SHA-2 digest | `Digest`, `ByteCount` |
| `Files/Archive` | Packs files and folders into one file | `Destination`, `EntryCount`, `ByteCount` |
| `Files/Extract` | Unpacks an archive | `Destination`, `EntryCount`, `ByteCount` |

## 1. Set up

```bash
dotnet add package GoldBull.Workflow.Steps.Files
```

```csharp
builder.Services.Configure<FileStepOptions>(options =>
{
    options.AllowedRoots.Add("/srv/workflow-data");
    options.ReadOnlyRoots.Add("/srv/reference-data");
});
builder.Services.AddWorkflowWorker(worker => worker.AddFilesSteps());
```

`AddFilesSteps` takes an optional key. With `AddFilesSteps("reports")` the options have the name `reports`, the steps
run as `reports/Files/Read` and so on, and a workflow calls `context.CreateClient<IFilesSteps>("reports")`.

The host does not start when a limit is zero or less, or when a root is not an absolute path.

## 2. Roots

| Option | The steps may |
|---|---|
| `AllowedRoots` | read and change what lies below these folders |
| `ReadOnlyRoots` | only read what lies below these folders |

- Both are empty by default, and then every path is refused.
- A path in a request is absolute. Symbolic links below a root are followed, and where they lead is checked again.
- A read-only folder wins over an allowed one, whichever of the two contains the other.
- A configured root, and a folder that holds one, is never deleted or moved, and no file is written in the place of a
  root.
- `Copy`, `Hash`, `Read`, `List` and the sources of `Archive` and `Extract` only read, so they work in a read-only root.
  `Move` removes its source, so both of its paths need an allowed root.

The check of a path is not a sandbox. Another process that can write below a root can swap a folder for a link between
the check and the use, and a hard link inside a root reaches its content wherever else that content is named. A named
pipe inside a root blocks a step that opens it. Give the roots to the workflows alone.

Keep the programs and working folders of the [Script step](script.md) outside every allowed root.

## 3. The steps

```csharp
IFilesSteps files = context.CreateClient<IFilesSteps>();

await files.WriteV1Async(new FileWriteRequestV1("/srv/workflow-data/out/report.csv", Text: report));
await files.ArchiveV1Async(new FileArchiveRequestV1(
    ["/srv/workflow-data/out"],
    "/srv/workflow-data/report.zip",
    FileArchiveFormat.Zip,
    Overwrite: true));
```

### Read and write

- `Read` returns UTF-8 text without its byte order mark, or Base64 when `AsBase64` is set. A file that is not UTF-8
  needs `AsBase64`. `ByteCount` and `Sha256` are those of the file. The content is kept in the workflow history.
- `Write` takes exactly one of `Text`, written as UTF-8 without a byte order mark, and `ContentBase64`. The folder has to
  exist. The content goes to a temporary file first and is then moved into place.
- A file that exists with other content is replaced only with `Overwrite`.

### Copy and move

- Both take one file, not a folder. The folder of the destination has to exist, and the destination appears only when it
  is complete.
- A destination with other content is replaced only with `Overwrite`. With the same content nothing is written and
  `AlreadyDone` is `true`; a move still removes the source.
- `Move` does not take a link. It copies the content and removes the source once the destination is complete. A source
  that changed during the copy is kept and the step fails.

### Delete

- A link is removed, never what it leads to.
- A folder with content needs `Recursive`. A recursive delete that fails can leave part of the folder.
- A path that does not exist is a success unless `IgnoreMissing` is `false`.

### List and hash

- `Pattern` matches names with `*` and `?`, ignoring case on Windows, and is at most 1,024 characters. `Recursive`
  includes subfolders. `MaxEntries` can only lower `MaxListEntries`.
- A link is listed with size 0 and is not entered. The order is that of the file system.
- `Truncated` is `true` when there are more entries, or when the step stopped looking.
- `Hash` takes `Sha256` (default), `Sha384` or `Sha512` and returns the digest in lower case hex.

## 4. Archives

The formats are `Zip`, `Tar`, `TarGz` and `GZip`. `GZip` holds one file.

### Archive

- Each source is stored under its own name, a folder with its content. Two sources with the same name fail the step.
- Links inside a source folder are left out. A source that is itself a link is followed.
- A name with a backslash or a colon fails the step.
- The destination must not be a source or lie inside one. An existing file needs `Overwrite`.
- `EntryCount` counts the files. The sources together, and the archive itself, stay within `MaxFileBytes`.

### Extract

Without `Format`, the name of the source decides: `.zip`, `.tar`, `.tar.gz`, `.tgz` or `.gz`. For `GZip` the destination
is a file, for the other formats a folder. The folder that holds the destination has to exist, and an existing
destination needs `Overwrite`, which replaces files of the same name and deletes nothing else.

The archive is treated as hostile. These fail the step:

- a link, a device, an encrypted entry, or two entries for one place,
- an entry name that is rooted or holds `..`, a backslash, a colon or a control character, on every platform,
- a name more than 128 folders deep,
- an archive that is cut off, a gzip file with other bytes after its end, or a zip entry that does not match its CRC-32,
- a zip index or tar headers far larger than the allowed number of entries needs,
- a link below the destination on the way to a target, also one that stays within the roots,
- a passed limit. The bytes that come out are counted, not the sizes that the archive states.

A failure names the source or the destination, never an entry of the archive.

A zip or tar archive is unpacked into a temporary folder first, and every target is checked before the destination
changes. A failure while files are put into a folder that already exists, such as a full disk, leaves the files already
moved.

## 5. Limits

| Option | Default | Applies to |
|---|---|---|
| `MaxInlineBytes` | 65,536 | The file that `Read` returns |
| `MaxFileBytes` | 1 GiB | Each file read or written, and an archive as a whole |
| `MaxListEntries` | 1,000 | The entries that `List` returns |
| `MaxListVisitedEntries` | 100,000 | The entries that `List` looks at, matching or not |
| `MaxArchiveEntries` | 10,000 | Files and folders of an archive, also folders that only a name implies |
| `MaxExtractedBytes` | 1 GiB | The bytes that one `Extract` writes |

`List` returns what it has with `Truncated` when it reaches one of its limits. The other steps fail at theirs. An
extracted file also stays within `MaxFileBytes`.

## 6. Permissions of written files

This section is about Unix. On Windows a new file gets what its folder gives it.

While a step writes a file, only the owner can read or write it. The finished file gets these permissions:

| Written by | Permissions |
|---|---|
| `Write`, new file | Those of any new file in that folder |
| `Write`, replaced file | Kept |
| `Copy` and `Move`, new destination | Those of the source |
| `Copy` and `Move`, replaced file | Kept, without any that the source does not give |
| `Archive` | Those of a new or the replaced file, without any that one of the sources does not give |
| `Extract` | Those of a new or the replaced file, without any that the archive does not give |

Permissions stored in an archive, such as the executable bit, are not applied. A `Copy` or `Write` that finds the content
already there changes nothing.

## 7. Running again

A refused request or a failed operation fails the step with a `StepFailureException`. The message can name a path and a
limit, never content.

The steps do not retry on their own. A workflow retry, such as `CreateRetryableClient`, runs a failed step again, and a
worker that stops in the middle of a step can also run it a second time. A retry also repeats refusals, so use the
`ShouldRetry` predicate of the [retry policy](authoring-guide-retries-entities-and-registration.md) when that matters.

| Step | When it runs again after a success |
|---|---|
| `Read`, `Hash`, `List` | Reads what is there now |
| `Write`, `Copy` | Succeeds when the file already holds the content |
| `Move` | Succeeds when the source is gone and a file is at the destination |
| `Delete` | Succeeds, unless `IgnoreMissing` is `false` |
| `Archive`, `Extract` | Fails without `Overwrite`; with it, writes again |

`Move` cannot compare content once the source is gone. A mistyped source therefore also succeeds, with `AlreadyDone`,
when a file is at the destination.

A worker that stops in the middle of a step can leave a temporary file or folder whose name ends in `.tmp`.

## 8. Files are local to a worker

A step works on the disk of the worker that runs it. A later step finds the file only when it runs on the same worker or
the folder is shared between the workers. For a chain of file steps, use a shared folder or one worker.
