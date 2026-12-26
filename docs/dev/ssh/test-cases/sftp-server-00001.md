# Test cases: SFTP server and transfers

Clause ids are requirements and gaps of [the SFTP requirements](../spec/sftp.md) and the other digest pages; "GoldBull design" marks behaviour of our own. SFTP is experimental and built from expired drafts. Tests run over in-memory channels with a filesystem double or a temporary directory.

## TC-SFTPSRV-001 All access goes through the backend

- Clause: SFT-67 (GoldBull design)
- Preconditions: A recording backend.
- Input: One request of each kind.
- Expected: Every file effect is a backend call and no other file access happens.

## TC-SFTPSRV-002 Replaceable backend

- Clause: SFT-67 (GoldBull design)
- Preconditions: A consumer in-memory backend.
- Input: Upload, list and download.
- Expected: No disk is used.

## TC-SFTPSRV-003 Backend failure

- Clause: SFT-67 (GoldBull design); SFT-9 (F02 section 7); GoldBull design
- Preconditions: A backend that throws.
- Input: A READ.
- Expected: Status FAILURE without the exception text and the subsystem stays open.

## TC-SFTPSRV-004 Root confinement

- Clause: SFT-67 (GoldBull design); SFT-10 (F02 sections 6.2 and 9, F13 section 13); GoldBull design
- Preconditions: A server with its built-in backend confined to a temporary root.
- Input: Absolute paths, `..` chains and a path through a link to outside.
- Expected: Status PERMISSION_DENIED for each.

## TC-SFTPSRV-005 Link created to outside

- Clause: SFT-10 (F02 sections 6.2 and 9, F13 section 13); GoldBull design
- Preconditions: A server with its built-in backend confined to a temporary root.
- Input: SYMLINK with an outside target, then OPEN through it.
- Expected: The OPEN answers PERMISSION_DENIED.

## TC-SFTPSRV-006 Link swapped during open

- Clause: SFT-10 (F02 sections 6.2 and 9, F13 section 13); GoldBull design
- Preconditions: A server with its built-in backend confined to a temporary root.
- Input: A directory is replaced by an outside link between check and open, repeatedly.
- Expected: No file outside the root is ever opened.

## TC-SFTPSRV-007 Reserved Windows names

- Clause: SFT-71 (GoldBull design)
- Preconditions: Windows.
- Input: OPEN of `CON`, `nul.txt` and `COM1`.
- Expected: Status PERMISSION_DENIED for each.

## TC-SFTPSRV-008 Windows streams and separators

- Clause: SFT-71 (GoldBull design)
- Preconditions: Windows.
- Input: Names `a:b`, `a\b`, `a.` and `a `.
- Expected: Status PERMISSION_DENIED for each.

## TC-SFTPSRV-009 Same names on Linux

- Clause: SFT-71 (GoldBull design); GoldBull design
- Preconditions: Linux.
- Input: Names `CON` and `a:b`.
- Expected: The files are created.

## TC-SFTPSRV-010 Null byte in a name

- Clause: GoldBull design
- Preconditions: A server with its built-in backend confined to a temporary root.
- Input: A name holding a NUL.
- Expected: Status BAD_MESSAGE.

## TC-SFTPSRV-011 Linux permissions

- Clause: SFT-G7 (F02 section 5)
- Preconditions: Linux.
- Input: Upload with mode 0600.
- Expected: The file has mode 0600.

## TC-SFTPSRV-012 Windows read only

- Clause: SFT-72 (GoldBull design)
- Preconditions: Windows.
- Input: SETSTAT without the owner write bit, then with it.
- Expected: The read-only attribute is set, then cleared.

## TC-SFTPSRV-013 Windows other bits

- Clause: SFT-72 (GoldBull design)
- Preconditions: Windows.
- Input: SETSTAT with execute and group bits and the owner write bit.
- Expected: Status OK and no other change.

## TC-SFTPSRV-014 Windows owner change

- Clause: SFT-72 (GoldBull design)
- Preconditions: Windows.
- Input: SETSTAT with uid and gid.
- Expected: Status OP_UNSUPPORTED.

## TC-SFTPSRV-015 Server account

- Clause: SFT-73 (GoldBull design)
- Preconditions: A server with its built-in backend confined to a temporary root.
- Input: Create, read, rename and remove.
- Expected: The files belong to the server process account.

## TC-SFTPSRV-016 Policy denies a path

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: A policy that denies `private/`.
- Input: OPEN and OPENDIR there.
- Expected: Status PERMISSION_DENIED.

## TC-SFTPSRV-017 Handle exhaustion

- Clause: SFT-68 (SFT-G4)
- Preconditions: Default settings and 128 open handles.
- Input: A 129th OPEN.
- Expected: Status FAILURE; after one CLOSE an OPEN succeeds.

## TC-SFTPSRV-018 Outstanding request cap

- Clause: SFT-68 (SFT-G4)
- Preconditions: A backend that does not answer.
- Input: 100 requests.
- Expected: The server reads no more than 64 ahead and memory stays bounded.

## TC-SFTPSRV-019 Handles closed with the session

- Clause: SFT-68 (SFT-G4); GoldBull design
- Preconditions: Open handles.
- Input: The channel drops.
- Expected: Every backend handle is closed.

## TC-SFTPSRV-020 Byte quota

- Clause: SFT-69 (GoldBull design)
- Preconditions: Version 3 and a quota of 1 MiB.
- Input: Upload 2 MiB.
- Expected: The write that would pass the quota answers FAILURE and the file holds no byte beyond the quota.

## TC-SFTPSRV-021 Quota status from version 5

- Clause: SFT-69 (GoldBull design)
- Preconditions: Version 5 and a full quota.
- Input: WRITE.
- Expected: Status QUOTA_EXCEEDED.

## TC-SFTPSRV-022 File count quota

- Clause: SFT-69 (GoldBull design)
- Preconditions: Version 3 and a file quota of 3 with 3 files.
- Input: Create a fourth.
- Expected: Status FAILURE and no file is created.

## TC-SFTPSRV-023 Quota with concurrent writers

- Clause: SFT-69 (GoldBull design)
- Preconditions: Two sessions of one user near the quota.
- Input: Both write at once.
- Expected: The total never passes the quota.

## TC-SFTPSRV-024 Sparse write against quota

- Clause: SFT-69 (GoldBull design); SFT-47 (F02 section 6.4)
- Preconditions: Version 3 and a quota of 1 MiB.
- Input: WRITE one byte at offset 2 GiB.
- Expected: Status FAILURE and the file is not extended.

## TC-SFTPSRV-025 Size set against quota

- Clause: SFT-69 (GoldBull design); SFT-30 (F05 section 5.3); GoldBull design
- Preconditions: Version 3 and a quota of 1 MiB.
- Input: SETSTAT size 2 GiB.
- Expected: Status FAILURE and the size is unchanged.

## TC-SFTPSRV-026 Bandwidth limit

- Clause: SFT-70 (GoldBull design)
- Preconditions: A limit of 1 MiB per second with no burst allowance and a controlled clock.
- Input: Download 3 MiB.
- Expected: The last byte arrives when the clock has advanced 3 seconds, not earlier, and no request fails.

## TC-SFTPSRV-027 Per user limit across sessions

- Clause: SFT-70 (GoldBull design)
- Preconditions: A per user limit and two sessions.
- Input: Both download.
- Expected: Their sum stays within the limit.

## TC-SFTPSRV-028 No limit by default

- Clause: SFT-69 (GoldBull design); SFT-70 (GoldBull design)
- Preconditions: Default settings.
- Input: A large upload.
- Expected: No quota or delay applies.

## TC-SFTPSRV-029 Resume download

- Clause: SFT-64 (GoldBull design)
- Preconditions: A local partial file and no `check-file` on the server.
- Input: Download with resume.
- Expected: The last block of the partial file, up to 64 KiB, is read first and compared. When it matches, the transfer
  reads on from the local length.

## TC-SFTPSRV-030 Resume upload

- Clause: SFT-64 (GoldBull design)
- Preconditions: A remote partial file and no `check-file`.
- Input: Upload with resume.
- Expected: WRITE starts at the remote size.

## TC-SFTPSRV-031 Resume with a changed prefix

- Clause: SFT-64 (GoldBull design)
- Preconditions: A server with `check-file` and a partial target whose content differs.
- Input: Resume.
- Expected: The transfer restarts at offset 0.

## TC-SFTPSRV-032 Resume with a longer target

- Clause: SFT-64 (GoldBull design)
- Preconditions: A partial target longer than the source.
- Input: Resume.
- Expected: The transfer fails and the target is unchanged.

## TC-SFTPSRV-033 Bulk pipelining

- Clause: SFT-65 (GoldBull design)
- Preconditions: A server double that delays replies.
- Input: Upload 10 MiB.
- Expected: At most 64 requests of 32768 data bytes are outstanding.

## TC-SFTPSRV-034 Bulk failure

- Clause: SFT-65 (GoldBull design)
- Preconditions: A server that fails one WRITE in the middle.
- Input: Upload.
- Expected: The call fails and reports the contiguous confirmed length.

## TC-SFTPSRV-035 Short reads

- Clause: SFT-65 (GoldBull design); SFT-46 (F02 sections 6.4 and 7)
- Preconditions: A server double that returns less than asked.
- Input: Download.
- Expected: The client asks for the rest and the file is complete.

## TC-SFTPSRV-036 Empty data loop

- Clause: SFT-77 (GoldBull design)
- Preconditions: A server double that returns zero bytes and never EOF.
- Input: Download.
- Expected: The client fails after 3 empty replies.

## TC-SFTPSRV-037 Recursive download

- Clause: SFT-66 (GoldBull design)
- Preconditions: A directory tree on the server.
- Input: Recursive download.
- Expected: The tree is copied below the target.

## TC-SFTPSRV-038 Hostile names from the server

- Clause: SFT-66 (GoldBull design)
- Preconditions: A server double listing `..`, `/etc/x`, `a/b`, `a\b`, `C:x` and `.`; the client runs on linux-x64
  and on win-x64.
- Input: Recursive download.
- Expected: Those entries are refused and nothing is written outside the target.

## TC-SFTPSRV-039 Links are not followed

- Clause: SFT-66 (GoldBull design)
- Preconditions: A tree with a link to its parent.
- Input: Recursive download.
- Expected: The link is skipped and the copy ends.

## TC-SFTPSRV-040 Cancel a transfer

- Clause: SFT-65 (GoldBull design); GoldBull design
- Preconditions: A running upload.
- Input: Cancel.
- Expected: No further request is sent and the handle is closed.

## TC-SFTPSRV-041 File operations are audited

- Clause: SFT-73 (GoldBull design); OPS-1 (NIST SP 800-92 section 4.2)
- Preconditions: A server with an audit sink.
- Input: Create, read, rename and remove.
- Expected: There is one event for each operation.

## TC-SFTPSRV-042 Telemetry of a session

- Clause: OPS-70 (GoldBull design)
- Preconditions: Listeners for the activity source and the meter `GoldBull.Ssh.Sftp.Server`.
- Input: An upload, a download, a request that fails, a refused read and a file that is left open.
- Expected: The session, each request with its status and each transfer with its duration and bytes are reported; the
  transfer of a file left open or refused is failed.

## TC-SFTPSRV-043 Made up names in telemetry

- Clause: OPS-72 (GoldBull design)
- Preconditions: Listeners for the activity source and the meter `GoldBull.Ssh.Sftp.Server`.
- Input: An extension and a request type the server does not know, and requests with paths and data of their own.
- Expected: The unknown ones appear as `extended` and `other`, and no span or tag holds a name, path or data.

## TC-SFTPSRV-044 Exit status of a clean end

- Clause: CON-34 (RFC 4254 section 6.10)
- Preconditions: A negotiated subsystem.
- Input: The client ends its input between two packets.
- Expected: `exit-status` 0, once, before the channel closes.

## TC-SFTPSRV-045 No success for a broken end

- Clause: CON-34 (RFC 4254 section 6.10); GoldBull design
- Preconditions: A negotiated subsystem.
- Input: The input ends inside the length of a packet; a packet of length 0.
- Expected: The channel closes without an `exit-status`.

## TC-SFTPSRV-046 Through a denied folder and back

- Clause: GoldBull design
- Preconditions: The built-in backend and a policy that denies the folder `secret` and all below it.
- Input: Paths, and links a client made, that go into `secret` and back out with `..`, through names that are there and
  names that are not; a `..` after a link that leads out of `secret`.
- Expected: Status PERMISSION_DENIED for each request. A path that backs out of allowed folders only is served, and the
  policy is asked for leave to read the attributes of each folder that is backed out of, not of the folders above where
  the path ends.

## TC-SFTPSRV-047 Through a denied folder of a consumer backend

- Clause: GoldBull design
- Preconditions: A consumer in-memory backend and a policy that denies the folder `secret`.
- Input: OPEN of paths that go into an allowed folder, and into `secret`, and back out with `..`.
- Expected: The first opens; the others answer PERMISSION_DENIED.

## TC-SFTPSRV-048 Copies and checksums are limited

- Clause: SFT-70 (GoldBull design)
- Preconditions: A session limit of 1 MiB per second, a controlled clock and a file of 2 MiB.
- Input: `check-file-name`, `check-file-handle`, `copy-file` and `copy-data` of the whole file.
- Expected: A checksum is answered after 2 seconds and a copy, whose reads and writes both count, after 4; not earlier.

## TC-SFTPSRV-049 A folder for each user

- Clause: SFT-69 (GoldBull design); GoldBull design
- Preconditions: The built-in backend added with a folder for each user, and a quota for each user.
- Input: Two users each fill their quota.
- Expected: Each file is in the folder of its user and neither upload counts against the other.
