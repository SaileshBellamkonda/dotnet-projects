# Test cases: SFTP middleware

"GoldBull design" marks behaviour of our own. Unless a case says otherwise, the path policies allow, a middleware over the SFTP context records its calls, an audit sink records events and time is controlled. The SFTP contexts are experimental.

## TC-MWSFTP-001 Each path judgement on the server

- Clause: GoldBull design
- Preconditions: An SFTP server and a recording path policy.
- Input: Open, list, stat, rename, remove, create a folder and use an extension that works on paths.
- Expected: The middleware is called once for each judgement the path policy gets, with the same user, operation and path.

## TC-MWSFTP-002 After the grant, before the records

- Clause: GoldBull design
- Preconditions: A middleware and a policy that holds writes for approval.
- Input: Open a file for writing.
- Expected: The middleware is called after the approval and before the `policy-decision` Success and `file-operation` events.

## TC-MWSFTP-003 A refused server operation

- Clause: GoldBull design
- Preconditions: A middleware that does not call `next`, then one that throws.
- Input: Remove, rename, create a folder and open for writing.
- Expected: Each gets permission denied, the file system is unchanged, a Denied event of the operation and path names the middleware, and no Success or `file-operation` event is recorded.

## TC-MWSFTP-004 Not called after a policy refusal

- Clause: GoldBull design
- Preconditions: A path policy that denies, then an approval that is declined.
- Input: Remove a file.
- Expected: The middleware is not called.

## TC-MWSFTP-005 Reads and writes on an open handle

- Clause: GoldBull design
- Preconditions: A file open for reading and writing.
- Input: Many reads and writes.
- Expected: The middleware is not called for any of them.

## TC-MWSFTP-006 A middleware that hangs

- Clause: GoldBull design
- Preconditions: A middleware that never returns.
- Input: Remove a file; advance the clock past the middleware time limit.
- Expected: Permission denied, the file stays and the refusal is recorded.

## TC-MWSFTP-007 Order with the builder and base contexts

- Clause: GoldBull design
- Preconditions: A middleware over the base server context and one over the SFTP context, ordered by the builder, and a command middleware.
- Input: Remove a file.
- Expected: The first two run in the builder's order; the command middleware is not called.

## TC-MWSFTP-008 Items of the connection

- Clause: GoldBull design
- Preconditions: A login middleware that sets an item and an SFTP middleware.
- Input: Log in and remove a file.
- Expected: The SFTP middleware sees the item.

## TC-MWSFTP-009 Accounts mode

- Clause: GoldBull design
- Preconditions: A server with operating system accounts.
- Input: List and rename, passing and then refusing.
- Expected: The middleware runs in the server process, not in the network or account process, once per judgement, is told the authenticated user, and a refusal matches that of one process.

## TC-MWSFTP-010 Once for each client operation

- Clause: GoldBull design
- Preconditions: A client SFTP middleware.
- Input: Each single operation of the client: resolve a path, get and set attributes, open, read a directory, remove, create and remove a folder, rename, read and create links.
- Expected: It is called once for each, with the operation and its paths, before the first packet.

## TC-MWSFTP-011 A refused client operation

- Clause: GoldBull design
- Preconditions: A refusing middleware.
- Input: Remove, rename and open for writing.
- Expected: Each call fails as refused and the server receives no packet for it.

## TC-MWSFTP-012 Argument checks come first

- Clause: GoldBull design
- Preconditions: A client SFTP middleware.
- Input: An operation with a null path.
- Expected: The argument exception is thrown and the middleware is not called.

## TC-MWSFTP-013 A refused transfer

- Clause: GoldBull design
- Preconditions: A refusing middleware.
- Input: Upload and download a file.
- Expected: No file data is sent or received, the server is unchanged and no local file is written.

## TC-MWSFTP-014 Folder copies and batches

- Clause: GoldBull design
- Preconditions: A folder of three files and a middleware that refuses one of them.
- Input: Upload and download the folder, and run a batch over the files.
- Expected: The middleware is called once for each file operation, never per packet, and no data of the refused file moves.

## TC-MWSFTP-015 Handles on the client

- Clause: GoldBull design
- Preconditions: An open file.
- Input: Several reads and writes through the handle and through a text reader or writer on it.
- Expected: The middleware was called for the open only.

## TC-MWSFTP-016 A base client context sees SFTP operations

- Clause: GoldBull design
- Preconditions: A middleware over the base client context.
- Input: Remove a file.
- Expected: It is called for the file operation.

## TC-MWSFTP-017 Other requests on an open handle on the client

- Clause: GoldBull design
- Preconditions: A file open for reading, plainly or as text, and a middleware that refuses everything but opens.
- Input: Get and set attributes, lock and unlock through the handle.
- Expected: Each is asked once with its operation and the path the file was opened by, fails as refused, and changes nothing.
