# Test cases: session recording

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS). Unless a case says
otherwise, the recording package is added and turned on, input recording is off, storage is a directory the test owns,
time is controlled and the session is a shell with a terminal. The case for a password typed at a prompt is in the
terminal case files and is not repeated.

## TC-REC-001 Off by default

- Clause: OPS-23 (GoldBull design)
- Preconditions: The package is added but recording is not turned on.
- Input: A shell session.
- Expected: No file is written.

## TC-REC-002 Content and version

- Clause: OPS-23 (GoldBull design)
- Preconditions: Recording on.
- Input: Output, a window change after 2 seconds, more output and exit status 3.
- Expected: The recording holds a format version and, with their times, both outputs, the resize and the exit
  status.

## TC-REC-003 Replay

- Clause: OPS-23 (GoldBull design)
- Preconditions: The recording of TC-REC-002.
- Input: Replay it.
- Expected: The same bytes come out in the same order with the same delays.

## TC-REC-004 Input recording on request

- Clause: OPS-24 (NIST SP 800-92 section 5.1.3)
- Preconditions: Input recording turned on.
- Input: Type a command.
- Expected: The typed bytes are recorded and marked as input.

## TC-REC-005 Secret typed with echo off

- Clause: OPS-76 (GoldBull design); OPS-24 (NIST SP 800-92 section 5.1.3)
- Preconditions: Input recording on; a program that says when its terminal does not echo; a client that sends a secret
  answer.
- Input: A command is typed, then the secret while echo is off. Repeat with the setting that keeps input typed without
  echo.
- Expected: By default the recording holds the command and not the secret; with the setting it holds both. The sending
  client logs the secret nowhere and records it nowhere.

## TC-REC-006 Chained recording

- Clause: OPS-25 (NIST SP 800-92 section 5.1.3); OPS-73 (GoldBull design)
- Preconditions: A finished recording.
- Input: Change one byte of a frame, remove a frame, and swap two frames; read each copy. Then change a byte and
  compute every later hash again.
- Expected: Each read of the first three fails and names the first broken position. The recomputed copy reads without
  error, and its last hash differs from the one in the audit event of the recording.

## TC-REC-007 Unknown format version

- Clause: OPS-73 (GoldBull design)
- Preconditions: A recording whose version number is raised by 1.
- Input: Open it.
- Expected: The reader refuses it before reading any frame.

## TC-REC-008 Truncated file

- Clause: OPS-73 (GoldBull design)
- Preconditions: A recording cut in the middle of a frame.
- Input: Read it.
- Expected: The frames before the cut are returned and then an error that names the position.

## TC-REC-009 Length field larger than the file

- Clause: OPS-73 (GoldBull design)
- Preconditions: A recording whose frame length is changed to 4294967295.
- Input: Read it.
- Expected: The reader reports a broken recording without allocating for the length.

## TC-REC-010 Append only and access

- Clause: OPS-25 (NIST SP 800-92 section 5.1.3)
- Preconditions: Linux and Windows.
- Input: Inspect a recording file during and after the session.
- Expected: Only the service account can read or write it, and the recorder never rewrites earlier bytes.

## TC-REC-011 Name from the peer

- Clause: OPS-25 (NIST SP 800-92 section 5.1.3); GoldBull design
- Preconditions: A user name `../../etc/passwd` accepted by a test authenticator.
- Input: A recorded session.
- Expected: The file is created inside the recording directory.

## TC-REC-012 Size limit and new part

- Clause: OPS-26 (NIST SP 800-92 sections 4.2 and 5.1.2); OPS-G12 (OPS-26)
- Preconditions: A limit of 1 MiB for one file.
- Input: 2.5 MiB of output.
- Expected: Three parts are written, each at most 1 MiB, and replay joins them.

## TC-REC-013 Default size limit

- Clause: OPS-G12 (OPS-26)
- Preconditions: Default settings.
- Input: 100 MiB of output and one byte more.
- Expected: A second part starts when the first reaches 100 MiB.

## TC-REC-014 Rotation and retention

- Clause: OPS-26 (NIST SP 800-92 sections 4.2 and 5.1.2)
- Preconditions: A retention of 7 days and recordings 6 and 8 days old.
- Input: Run the retention step.
- Expected: Only the 8 day old recording is removed.

## TC-REC-015 Storage full

- Clause: OPS-26 (NIST SP 800-92 sections 4.2 and 5.1.2); OPS-G12 (OPS-26)
- Preconditions: A storage double that fails on write; default settings.
- Input: Output in a recorded session, then a new session.
- Expected: The running session ends and the new one is refused.

## TC-REC-016 Continue unrecorded

- Clause: OPS-G12 (OPS-26)
- Preconditions: The storage double of TC-REC-015 and the setting to continue.
- Input: Output in a session.
- Expected: The session continues and an audit event says recording stopped, with the session.

## TC-REC-017 Recording cannot start

- Clause: OPS-G12 (OPS-26); GoldBull design: the start-up check
- Preconditions: A recording directory that cannot be written.
- Input: Start the server.
- Expected: The start fails and names the directory.

## TC-REC-018 Slow storage

- Clause: OPS-26 (NIST SP 800-92 sections 4.2 and 5.1.2); OPS-46 (GoldBull design); GoldBull design
- Preconditions: A storage double that takes 1 second per write.
- Input: A program that writes 64 MiB.
- Expected: The program is held back by back pressure, the connection buffers at most 16 MiB and no output is
  missing from the recording.

## TC-REC-019 Existing folder open to other accounts

- Clause: OPS-25 (NIST SP 800-92 section 5.1.3); GoldBull design
- Preconditions: Linux. A recording folder that exists with group or other access, and one with owner access only.
- Input: Start the server.
- Expected: The first logs one warning that names the folder, the second none; the mode of neither changes.
