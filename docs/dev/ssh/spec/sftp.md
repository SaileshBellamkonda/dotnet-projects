# SFTP requirements

The SSH File Transfer Protocol, protocol versions 3 to 6, and the separate extensions draft. No RFC was published:
every source here is an Internet-Draft of the secsh working group and has expired. SFTP is therefore marked
experimental and is off by default. The drafts were read on 22 December 2026.

| Short name | Document | Protocol version | Dated | Expired |
|---|---|---|---|---|
| F02 | draft-ietf-secsh-filexfer-02 | 3 | October 2001 | 1 April 2002 |
| F03, F04 | draft-ietf-secsh-filexfer-03 and -04 | 4 | October and December 2002 | 16 April and 18 June 2003 |
| F05 | draft-ietf-secsh-filexfer-05 | 5 | January 2004 | 1 July 2004 |
| F13 | draft-ietf-secsh-filexfer-13 | 6 | July 2006 | 11 January 2007 |
| EXT | draft-ietf-secsh-filexfer-extensions-00 | extensions to any version | January 2006 | 22 July 2006 |

Each requirement has an id, a strength (the source's RFC 2119 keyword) and a
source. Where a table names one version, the clause applies from that version on unless a later one changes it.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Common requirements

Subsystem name `sftp`. A packet is `uint32 length`, `byte type`, data; the length excludes itself (F02 sections 2
and 3, F13 section 4).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-1 | SHOULD | A server accepts packets of at least 34000 bytes, enough for 32768 bytes of data. | F02 section 3, F13 section 4 |
| SFT-2 | MUST | The client sends INIT with its version; the server answers VERSION with the lower of both. | F02 section 4 |
| SFT-3 | MUST | Unknown extensions in VERSION are ignored. | F02 section 4, F13 section 5.2 |
| SFT-4 | MUST | Every request gets exactly one response with its request id; responses may be out of order. | F02 section 7, F13 section 9 |
| SFT-5 | MUST | Requests on one file take effect in the order received. | F02 section 6.1, F13 section 4.1 |
| SFT-6 | MUST | A handle is opaque to the client and at most 256 bytes long. | F02 sections 6 and 7 |
| SFT-7 | MUST | A server validates every handle; a client uses no closed or invented handle. | F02 sections 6 and 9 |
| SFT-8 | MUST | An unknown extended request gets status OP_UNSUPPORTED. | F02 section 8 |
| SFT-9 | MUST NOT | NO_CONNECTION and CONNECTION_LOST are never sent by a server. | F02 section 7 |
| SFT-10 | MUST | A server resolves `..` and symbolic links before it checks access, and refuses a path that resolves outside the permitted root. | F02 sections 6.2 and 9, F13 section 13 |

`/` separates path parts, a leading `/` makes a path absolute, others are relative to the home directory, and an
empty path is the home directory (F02 section 6.2). An extension is named `name@domain`, or without `@` when the
IETF defines it (F02 section 8, F13 section 4.2).

## Packet types

| Type | Name | Versions |
|---|---|---|
| 1, 2 | INIT, VERSION | 3 to 6 |
| 3 to 6 | OPEN, CLOSE, READ, WRITE | 3 to 6 |
| 7 to 10 | LSTAT, FSTAT, SETSTAT, FSETSTAT | 3 to 6 |
| 11 to 15 | OPENDIR, READDIR, REMOVE, MKDIR, RMDIR | 3 to 6 |
| 16 to 19 | REALPATH, STAT, RENAME, READLINK | 3 to 6 |
| 20 | SYMLINK | 3 to 5 |
| 21 to 23 | LINK, BLOCK, UNBLOCK | 6 |
| 101 to 105 | STATUS, HANDLE, DATA, NAME, ATTRS | 3 to 6 |
| 200, 201 | EXTENDED, EXTENDED_REPLY | 3 to 6 |
| 210 to 255 | reserved for extensions | from 4 |

Sources: F02 section 3, F03 section 3, F13 section 4.3.

## Version 3

Source F02. All fields after `uint32 id`.

| Request | Fields | Reply | Section |
|---|---|---|---|
| OPEN | `string filename`, `uint32 pflags`, `ATTRS` | HANDLE or STATUS | 6.3 |
| CLOSE | `string handle` | STATUS | 6.3 |
| READ | `string handle`, `uint64 offset`, `uint32 length` | DATA or STATUS | 6.4 |
| WRITE | `string handle`, `uint64 offset`, `string data` | STATUS | 6.4 |
| REMOVE | `string filename` | STATUS | 6.5 |
| RENAME | `string oldpath`, `string newpath` | STATUS | 6.5 |
| MKDIR, RMDIR | `string path` (MKDIR adds `ATTRS`) | STATUS | 6.6 |
| OPENDIR, READDIR | `string path`, `string handle` | HANDLE, NAME or STATUS | 6.7 |
| STAT, LSTAT, FSTAT | `string path` or `string handle` | ATTRS or STATUS | 6.8 |
| SETSTAT, FSETSTAT | `string path` or `string handle`, `ATTRS` | STATUS | 6.9 |
| READLINK, SYMLINK | `string path`; `string linkpath`, `string targetpath` | NAME; STATUS | 6.10 |
| REALPATH | `string path` | NAME with one absolute name | 6.11 |

| Item | Layout or values | Section |
|---|---|---|
| Open flags | READ 0x1, WRITE 0x2, APPEND 0x4, CREAT 0x8, TRUNC 0x10, EXCL 0x20 | 6.3 |
| ATTRS | `uint32 flags`, `uint64 size`, `uint32 uid`, `uint32 gid`, `uint32 permissions`, `uint32 atime`, `uint32 mtime`, `uint32 count`, pairs of strings | 5 |
| ATTRS flags | SIZE 0x1, UIDGID 0x2, PERMISSIONS 0x4, ACMODTIME 0x8, EXTENDED 0x80000000 | 5 |
| STATUS | `uint32 code`, `string message`, `string language` | 7 |
| NAME | `uint32 count`, then `string filename`, `string longname`, `ATTRS` | 7 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-11 | MUST | TRUNC and EXCL require CREAT. | F02 section 6.3 |
| SFT-12 | MUST | A flag bit that the version does not define is a protocol error. | F02 section 5 |
| SFT-13 | SHOULD | Unknown extended attributes are ignored. | F02 section 5 |
| SFT-14 | SHOULD NOT | A client does not parse `longname`; it uses the attributes. | F02 section 7 |
| SFT-15 | MUST | RENAME fails when the new name exists. | F02 section 6.5 |
| SFT-16 | SHOULD | A client closes directory handles, also after an error. | F02 section 6.7 |

Status codes: 0 OK, 1 EOF, 2 NO_SUCH_FILE, 3 PERMISSION_DENIED, 4 FAILURE, 5 BAD_MESSAGE, 6 NO_CONNECTION, 7
CONNECTION_LOST, 8 OP_UNSUPPORTED (F02 section 7).

## Version 3 file operations

These rows also apply to later versions unless one of them changes a rule.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-46 | MUST | READ returns at most the length asked; for a regular file it returns that length unless the file ends first, and a read with nothing before the end answers status EOF. | F02 sections 6.4 and 7 |
| SFT-47 | MUST | WRITE past the end extends the file, and the gap reads as zero octets. | F02 section 6.4 |
| SFT-48 | MUST | With APPEND every write goes to the end of the file. | F02 section 6.3 |
| SFT-49 | MUST | With EXCL an OPEN of an existing file fails. | F02 section 6.3 |
| SFT-50 | MUST | MKDIR fails when the path exists; RMDIR fails for a missing, non-empty or non-directory path; REMOVE does not remove a directory. | F02 sections 6.5 and 6.6 |
| SFT-51 | MUST | OPENDIR fails for a path that is not a readable directory, and READDIR on a handle from OPEN is a protocol error. | F02 section 6.7 |
| SFT-52 | MUST | STAT follows symbolic links and LSTAT does not. | F02 section 6.8 |
| SFT-53 | MUST | READLINK and REALPATH answer with exactly one name. | F02 sections 6.10 and 6.11 |
| SFT-80 | MUST | A missing file answers NO_SUCH_FILE, insufficient rights PERMISSION_DENIED, and a READ or READDIR with nothing left EOF. | F02 section 7 |
| SFT-82 | MUST | An extension of your own is named `name@domain`; a name without `@` is one the IETF defines. | F02 section 8, F13 section 4.2 |

## Version 4

Source F04, the last draft of version 4. Changes against version 3:

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-17 | MUST NOT | INIT carries no extensions; a client sends them as extended requests afterwards. | F04 section 4.1 |
| SFT-18 | MUST | File names are UTF-8 in shortest form; a server does its own normalization. | F04 section 6.2 |
| SFT-19 | MUST | Clients support the `newline` extension, which changes the default `\r\n` text separator. | F04 section 4.3 |
| SFT-20 | MUST | With TEXT (0x40), the offset of READ and WRITE is ignored. | F04 section 6.3 |
| SFT-21 | MUST | A client handles OP_UNSUPPORTED for non-sequential reads and writes of text files. | F04 section 6.3 |
| SFT-22 | MUST NOT | Attribute flag 0x2 is not used. | F04 section 5.1 |
| SFT-23 | MUST | READDIR with nothing left returns status EOF. | F04 section 6.7 |
| SFT-81 | MUST | Version 4 NAME entries have no `longname`. | F04 section 7 |

- ATTRS is `uint32 flags`, `byte type`, then by flag: `uint64 size`, `string owner`, `string group`,
  `uint32 permissions`, access, create and modify times (each 64-bit seconds plus optional `uint32` nanoseconds),
  `string acl`, extended pairs (F04 section 5).
- Flags: SIZE 0x1, PERMISSIONS 0x4, ACCESSTIME 0x8, CREATETIME 0x10, MODIFYTIME 0x20, ACL 0x40, OWNERGROUP 0x80,
  SUBSECOND_TIMES 0x100, EXTENDED 0x80000000 (F04 section 5.1, F03 section 5.1; see SFT-G2).
- Type: 1 regular, 2 directory, 3 symbolic link, 4 special, 5 unknown (F04 section 5.2).
- The ACL is `uint32 count` and per entry type, flag, mask and `string who` (F04 section 5.7).
- STAT, LSTAT and FSTAT add `uint32 flags`, a hint of wanted attributes (F04 section 6.8).
- NAME entries have no `longname` (F04 section 7).
- New status codes: 9 INVALID_HANDLE, 10 NO_SUCH_PATH, 11 FILE_ALREADY_EXISTS, 12 WRITE_PROTECT, 13 NO_MEDIA (F04
  section 7).
- Extended request `text-seek` (`string handle`, `uint64 line`) (F04 section 6.3).

## Version 5

Source F05. Changes against version 4:

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-24 | MUST | A feature the server cannot support returns OP_UNSUPPORTED. | F05 section 4.4 |
| SFT-25 | MUST | OPEN is `filename`, `uint32 desired-access`, `uint32 flags`, `ATTRS`; dispositions are supported. | F05 section 6.3.1 |
| SFT-26 | MUST | CREATE_NEW on an existing file returns FILE_ALREADY_EXISTS. | F05 section 6.3.1 |
| SFT-27 | MUST | A lock flag the server cannot guarantee returns OP_UNSUPPORTED. | F05 section 6.3.1 |
| SFT-28 | MUST | RENAME takes `uint32 flags`; without OVERWRITE an existing target fails. | F05 section 6.5 |
| SFT-29 | MUST | ATOMIC rename that cannot be atomic returns OP_UNSUPPORTED. | F05 section 6.5 |
| SFT-30 | MUST | A size in SETSTAT truncates or extends the file. | F05 section 5.3 |
| SFT-31 | MUST NOT | Permission bits outside the listed POSIX bits are not sent. | F05 section 5.5 |

- Extension `supported` in VERSION: attribute mask, attribute bits, open flags, access mask, `max-read-size`,
  extension names (F05 section 4.4).
- New attribute flag BITS 0x200 with `uint32 attrib-bits` (readonly, system, hidden, case insensitive, archive,
  encrypted, compressed, sparse, append only, immutable, sync) (F05 sections 5.1 and 5.8).
- New types: 6 socket, 7 character device, 8 block device, 9 FIFO (F05 section 5.2).
- `flags`: disposition in bits 0 to 2 (0 create new, 1 create or truncate, 2 open existing, 3 open or create, 4
  truncate existing), 0x8 append, 0x10 atomic append, 0x20 text, 0x40, 0x80, 0x100 read, write and delete locks
  (F05 section 6.3.1).
- Rename flags: OVERWRITE 0x1, ATOMIC 0x2, NATIVE 0x4 (F05 section 6.5).
- STATUS may carry error data. New codes: 14 NO_SPACE_ON_FILESYSTEM, 15 QUOTA_EXCEEDED, 16 UNKNOWN_PRINCIPAL, 17
  LOCK_CONFLICT (F05 section 7).

## Version 6

Source F13. Changes against version 5:

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-32 | MUST | Extra data at the end of a valid packet is ignored; an unknown type gets OP_UNSUPPORTED. | F13 sections 4 and 4.3 |
| SFT-33 | MUST | The server sends the `supported2` extension in VERSION. | F13 section 5.4 |
| SFT-34 | MUST | A `version-select` is the first request and names a listed version, else the channel closes. | F13 section 5.5 |
| SFT-35 | MUST | Without `filename-charset`, names are UTF-8. Clients support UTF-8. | F13 section 6 |
| SFT-36 | MUST | An unrecognized attribute extension fails the request as unsupported. | F13 section 7.14 |
| SFT-37 | MUST | Access is limited to the user's rights, whatever `desired-access` asks. | F13 section 8.1.1.2 |
| SFT-38 | MUST | With NOFOLLOW, a final symbolic link fails with LINK_LOOP. | F13 section 8.1.1.3 |
| SFT-39 | MUST | REMOVE of a link removes the link; of a directory it returns FILE_IS_A_DIRECTORY. | F13 section 8.3 |
| SFT-40 | MUST | REALPATH with NO_CHECK neither fails on a missing path nor resolves links. | F13 section 8.9 |
| SFT-41 | MUST | An unknown status code is handled like FAILURE. | F13 section 9.1 |

- Extensions: `versions`, `version-select`, `newline`, `filename-charset`, `filename-translation-control`,
  `acl-supported`, `supported2` (F13 sections 5 and 6).
- New ATTRS fields: `allocation-size` 0x400, `text-hint` 0x800, `mime-type` 0x1000, `link-count` 0x2000,
  `untranslated-name` 0x4000, `ctime` 0x8000, `attrib-bits-valid` with BITS; the ACL gains a leading `acl-flags`
  (F13 sections 7 to 7.9).
- OPEN flags add advisory locking 0x200, NOFOLLOW 0x400, delete on close 0x800, audit access 0x1000, backup 0x2000,
  backup stream 0x4000, override owner 0x8000 (F13 section 8.1.1.3).
- LINK is `string new-link-path`, `string existing-path`, `bool symbolic` (F13 section 8.7).
- BLOCK is `handle`, `uint64 offset`, `uint64 length`, `uint32 mask`; UNBLOCK must match offset and length (F13
  section 8.8).
- REALPATH takes an optional control byte (1 no check, 2 stat if present, 3 stat always) and path parts to compose
  (F13 section 8.9).
- DATA may end with `bool end-of-file`, NAME with `bool end-of-list` (F13 sections 9.3 and 9.4).
- New codes 18 to 31: DIR_NOT_EMPTY, NOT_A_DIRECTORY, INVALID_FILENAME, LINK_LOOP, CANNOT_DELETE,
  INVALID_PARAMETER, FILE_IS_A_DIRECTORY, BYTE_RANGE_LOCK_CONFLICT, BYTE_RANGE_LOCK_REFUSED, DELETE_PENDING,
  FILE_CORRUPT, OWNER_INVALID, GROUP_INVALID, NO_MATCHING_BYTE_RANGE_LOCK (F13 section 9.1).

## Version 5 and 6 open dispositions

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-54 | MUST | OPEN_EXISTING and TRUNCATE_EXISTING on a missing file answer NO_SUCH_FILE; OPEN_OR_CREATE creates it. | F13 section 8.1.1.3 |
| SFT-55 | MUST | With APPEND_DATA the offset of WRITE is ignored and data goes to the end. | F13 section 8.1.1.3 |
| SFT-74 | MUST | BLOCK takes a handle, offset, length and mask; a range overlapping a granted lock answers BYTE_RANGE_LOCK_REFUSED, and UNBLOCK names the same offset and length. | F13 section 8.8 |

## Extensions draft

| Name | Request data | Reply | Section |
|---|---|---|---|
| `vendor-id` | vendor, product, version strings, `uint64 build` (also in VERSION) | STATUS | 2 |
| `check-file-handle`, `check-file-name` | handle or name, hash list, `uint64 start`, `uint64 length`, `uint32 block` | EXTENDED_REPLY with algorithm and hashes | 3 |
| `space-available` | `string path` | four `uint64` byte counts, `uint32` unit | 4 |
| `home-directory` | `string user` | NAME or STATUS | 5 |
| `copy-file` | source, destination, `bool overwrite` | STATUS | 6 |
| `copy-data` | read handle, offset, length (0 to end), write handle, offset | STATUS | 7 |
| `get-temp-folder`, `make-temp-folder` | none | NAME or STATUS | 8 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-42 | MUST | A server picks the first hash of the list it supports. | EXT section 3 |
| SFT-43 | MUST | A non-zero block size is 256 or more. | EXT section 3 |
| SFT-44 | Design | `copy-data` with overlapping ranges in one handle fails with INVALID_PARAMETER; quotas apply as for writes. | EXT section 7 |
| SFT-45 | MUST | `home-directory` for a user other than the authenticated one fails with PERMISSION_DENIED unless policy allows it. | EXT section 9 |

## Extension behaviour

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-56 | MUST | `check-file-handle` answers INVALID_HANDLE for a handle not returned by OPEN, and PERMISSION_DENIED when the handle was opened without read access. | EXT section 3 |
| SFT-57 | MUST | `check-file` hashes each block of the range on its own, the last over the remainder; a length of 0 means to the end and a block size of 0 one hash. | EXT section 3 |
| SFT-58 | SHOULD | `check-file-name` on a directory answers FILE_IS_A_DIRECTORY. | EXT section 3 |
| SFT-59 | SHOULD | A `vendor-id` request is answered with status OK. | EXT section 2 |
| SFT-60 | MUST | `space-available` reports 0 for a value the server does not know. | EXT section 4 |
| SFT-61 | MUST | An empty name in `home-directory` means the authenticated user. | EXT section 5 |
| SFT-62 | MAY | A server removes a folder of `make-temp-folder` and its contents when the connection closes; ours leaves removal to the client unless configured. | EXT section 8 |
| SFT-75 | MUST | `copy-file` copies the source to the destination on the server and answers with a status. | EXT section 6 |
| SFT-76 | MUST | `copy-data` copies as a series of reads and writes on the two handles would; a length of 0 means to the end of the source. | EXT section 7 |
| SFT-78 | MAY | A server also sends `vendor-id` in VERSION with vendor name, product name, product version and build number. | EXT section 2 |
| SFT-79 | MUST | `make-temp-folder` creates a folder in the preferred temporary location and answers with its path. | EXT section 8 |

## Transfer, backend and limits

| Id | Strength | Requirement | Source |
|---|---|---|---|
| SFT-63 | Design | SFTP is off until it is enabled, on client and server. | GoldBull design |
| SFT-64 | Design | A resumed download continues at the local length and a resumed upload at the remote size. A partial target longer than its source fails the transfer. The existing part is compared first: all of it where `check-file` is offered, else its last block of up to 64 KiB. A part that differs or cannot be compared restarts from offset 0. | GoldBull design |
| SFT-65 | Design | A bulk transfer keeps at most 64 requests outstanding with 32768 data octets each by default, both configurable; a failed request fails the transfer, which reports the contiguous length confirmed. | GoldBull design |
| SFT-66 | Design | A recursive download refuses a server name that holds a path separator, a backslash or a drive prefix, on every platform, is `.` or `..`, or is absolute (the first `.` and the first `..` of a listing, which every listing holds, are passed over, and a repeat is refused), and writes nothing outside the target directory; it does not follow symbolic links by default. | GoldBull design |
| SFT-67 | Design | The server reaches files only through a replaceable filesystem backend; the built-in one is confined to a configured root. | GoldBull design |
| SFT-68 | Design | A session holds at most 128 open handles and 64 outstanding requests by default, both configurable; an OPEN beyond the first answers FAILURE. | SFT-G4 |
| SFT-69 | Design | Per-user byte and file quotas are configurable and unset by default. A write that would pass a quota writes nothing and answers QUOTA_EXCEEDED from version 5 and FAILURE below. | GoldBull design |
| SFT-70 | Design | Bandwidth limits per session and per user are configurable and unset by default; they delay requests and never fail them. | GoldBull design |
| SFT-71 | Design | On Windows the server refuses with PERMISSION_DENIED a path part that is a reserved device name, holds `:` or `\`, or ends in a dot or space. | GoldBull design |
| SFT-72 | Design | On Windows the owner write bit sets or clears the read-only attribute and other permission bits are ignored; a change of owner or group answers OP_UNSUPPORTED. | GoldBull design |
| SFT-73 | Design | Files are created and accessed as the server process account, and every file operation is an audit event. | GoldBull design |
| SFT-77 | Design | A transfer fails after 3 DATA replies in a row that carry no bytes and no end of file. | GoldBull design |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| SFT-G1 | F02 to F05 section 4, F13 section 5 | Which draft revision stands for versions 4 and 5. | F04 for version 4, the draft before the first that states 5; F05 for 5; F13 for 6. Revisions 06 to 12 were not read. Revision 06 is the first to state version 6. |
| SFT-G2 | F04 section 5.1 | PERMISSIONS is printed as 0x40, the same value as ACL. | 0x4, as in F03 and F05. |
| SFT-G3 | F02 section 3 | No upper limit on packet length. | Caller-set limit, default 256 KiB; close beyond it. |
| SFT-G4 | F02 section 6 | No limit on outstanding requests or open handles. | Configurable caps in client and server. |
| SFT-G5 | F02 section 4 | A first packet other than INIT or VERSION, or a version below 3. | Close the subsystem; versions below 3 are not supported. |
| SFT-G6 | F02 section 6.10 | Argument order of SYMLINK is as printed; peers may differ and cannot be checked against other documents. | Follow the text; verify by interoperability test. |
| SFT-G7 | F02 section 5 | Permission bits are only "as defined by posix". | The values of F05 section 5.5. |
| SFT-G8 | F13 section 5.1 | Sending 3 with `version-select` against sending 6. | Send 6; use the answered version. |
| SFT-G9 | F13 sections 8.3 and 8.6 | Behaviour of a partly failed SETSTAT. | Report the failure; promise no rollback. |
| SFT-G10 | EXT section 3 | `check-file` names MD5, SHA-1 and CRC32. | Offer SHA-2 only; others by plug-in. |
| SFT-G11 | F02 sections 6.7 and 7 | SFT-51 names no status for a protocol error on a handle. | BAD_MESSAGE. |
| SFT-G12 | F02 section 7 | Version 3 has no code for an existing target or an unknown or closed handle. | FAILURE; from version 4 FILE_ALREADY_EXISTS and INVALID_HANDLE. |
| SFT-G13 | F02 section 5 | SFT-12 names no reaction. | Status BAD_MESSAGE, in every version; the subsystem stays open. |
| SFT-G14 | F02 section 8 | Version 3 does not say what an unknown request type gets. | OP_UNSUPPORTED. |
| SFT-G15 | F02 section 3 | A packet whose fields do not fit its length. | BAD_MESSAGE when the request id can be read, otherwise close the subsystem. |

## What an extension contract must express

A plugged-in SFTP extension must express: its name, VERSION data, request encoding, the reply (status, a standard
response or EXTENDED_REPLY) and any negotiated packet types from 210 to 255.
