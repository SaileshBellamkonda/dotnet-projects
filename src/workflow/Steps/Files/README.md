# GoldBull.Workflow.Steps.Files

Workflow steps that work on files of the worker, below configured folders.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Files
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Files;

builder.Services.Configure<FileStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddFilesSteps());
```

Give `AddFilesSteps` a service key to register a second set with its own folders and limits.

## Steps

| Step | What it does |
|------|--------------|
| `Files/Read` | Returns a small file as UTF-8 text or Base64, with its size and SHA-256 digest. |
| `Files/Write` | Writes text or Base64 bytes to a file, all or nothing. |
| `Files/Copy` | Copies a file. |
| `Files/Move` | Moves or renames a file. |
| `Files/Delete` | Deletes a file, a link or a folder; a folder with content needs `Recursive`. |
| `Files/List` | Lists a folder, optionally with a `*` and `?` pattern and its subfolders. |
| `Files/Hash` | Returns the SHA-256, SHA-384 or SHA-512 digest of a file. |
| `Files/Archive` | Packs files and folders into a zip, tar, tar.gz or gzip file. |
| `Files/Extract` | Unpacks a zip, tar, tar.gz or gzip file. |

## Folders

`AllowedRoots` holds the folders that the steps may read and change, `ReadOnlyRoots` those they may only read. With
neither, every path is refused. Paths are absolute. A read-only folder wins over an allowed one. Links are followed and
checked again. A configured root, and a folder that holds one, is never deleted or moved, and no file is written in the
place of a root.

The check is not a sandbox. Another process that can write below a root can swap a folder for a link between the check
and the use, and a hard link inside a root reaches its content wherever else it is named. A named pipe inside a root
blocks a step that opens it. Give the roots to the workflows alone.

## Limits

| Option | Default | Applies to |
|--------|---------|------------|
| `MaxInlineBytes` | 65,536 | The file that `Read` returns |
| `MaxFileBytes` | 1 GiB | Each file read or written, and an archive as a whole |
| `MaxListEntries` | 1,000 | The entries that `List` returns; it sets `Truncated` when there are more |
| `MaxListVisitedEntries` | 100,000 | The entries that `List` looks at, matching or not; past it the result is `Truncated` |
| `MaxArchiveEntries` | 10,000 | Files and folders of an archive |
| `MaxExtractedBytes` | 1 GiB | The bytes that one `Extract` writes |

## Permissions

On Unix only the owner can read or write a file while a step writes it. A new file that `Write` makes gets the usual
permissions, and a replaced one keeps its own. `Copy` and `Move` give a new destination the permissions of the source.
A file that is replaced by a copy, a move, an archive or an extraction gets no permission that the source did not give
and the file it replaces did not have.

## Running again

Files are local to a worker: a later step sees them only when it runs on the same worker or the folder is shared.

`Write` and `Copy` succeed when the file already holds the content, `Move` when the source is gone and the destination is
there, and `Delete` ignores a missing path unless told not to. `Archive` and `Extract` need `Overwrite` to run again.

## Archives

`Archive` leaves out the links inside a folder and refuses names with a backslash or a colon.

`Extract` treats the archive as hostile:

- Only files and folders are unpacked. Links, devices, encrypted entries and two entries for one place fail the step.
- Entry names that are rooted or hold `..`, a backslash, a colon or a control character fail it on every platform, as
  do names more than 128 folders deep.
- The limits apply to the bytes that come out, not to the sizes that the archive states.
- A cut-off archive fails the step. A gzip file with other bytes after its end counts as cut off.
- A zip entry whose content does not match its CRC-32 fails the step.
- A failure names the source or the destination, never an entry of the archive.
- The archive is unpacked into a temporary folder and every target is checked before the destination changes. A link on
  the way to a target fails the step. A failure while files are put into an existing folder leaves those already moved.
- The folder that holds the destination has to exist. An existing destination needs `Overwrite`, which replaces files of
  the same name and deletes nothing else.
- Permissions stored in the archive, such as the executable bit, are not applied.

The format follows the name of the source (`.zip`, `.tar`, `.tar.gz`, `.tgz`, `.gz`) unless the request gives it. For
gzip the destination is a file, for the others a folder.

## Guide

[Working with files in a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/files.html)
