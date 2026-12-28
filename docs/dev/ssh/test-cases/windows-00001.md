# Test cases: network process on Windows

The restricted network process of a Windows server, its handover, the feed pipe and the start checks are GoldBull design
over documented Windows functions (Microsoft Learn). The cases that need SYSTEM run through
`scripts/pwsh/Invoke-SshSystemTests.ps1`; the others run on Windows as any test does, and 009 to 011 and 023 on every system.

## TC-WINDOWS-001 SYSTEM test runner

- Clause: GoldBull design
- Preconditions: The SYSTEM test step.
- Input: Run a test of the trait.
- Expected: It runs as NT AUTHORITY\SYSTEM.

## TC-WINDOWS-002 Token minimum

- Clause: GoldBull design
- Preconditions: SYSTEM.
- Input: Make the token of a network process.
- Expected: LocalService, low integrity, no privilege but that of passing through folders, no administrator.

## TC-WINDOWS-003 Token of the server

- Clause: GoldBull design
- Preconditions: SYSTEM.
- Input: Check the token of the server itself.
- Expected: It is not that of a network process.

## TC-WINDOWS-004 Sibling processes

- Clause: GoldBull design
- Preconditions: Two restricted network processes.
- Input: Under the token of a network process, ask for each right on the other process and each of its threads alone,
  and for the same rights on one whose descriptor admits the account.
- Expected: On the other one, access is denied while it runs; on the admitting one, the rights are given.

## TC-WINDOWS-005 Kill

- Clause: GoldBull design
- Preconditions: A network process.
- Input: Kill it.
- Expected: It ends.

## TC-WINDOWS-006 Started by hand

- Clause: GoldBull design
- Preconditions: No channel in the environment.
- Input: Start the program with the arguments of a network process.
- Expected: It exits with the code of a process that no server started.

## TC-WINDOWS-007 Socket handover

- Clause: GoldBull design
- Preconditions: A separated server that runs as SYSTEM, on TCP.
- Input: Log in and run a command.
- Expected: The restricted process serves the session.

## TC-WINDOWS-008 Relayed carrier

- Clause: GoldBull design
- Preconditions: As above, with a carrier that is no socket.
- Input: Log in and run a command.
- Expected: The carrier reaches the process over a pipe.

## TC-WINDOWS-009 Hostile handover message

- Clause: GoldBull design
- Preconditions: None.
- Input: An unknown kind, a negative or oversized length, a handle value of the wrong size.
- Expected: Each is refused; an empty message gives no client.

## TC-WINDOWS-010 Command line and environment

- Clause: GoldBull design
- Preconditions: None.
- Input: Arguments with spaces, quotes and backslashes; variables out of order.
- Expected: Quoted as the C runtime reads them; the block is sorted and ended.

## TC-WINDOWS-011 Restricted argument

- Clause: GoldBull design
- Preconditions: None.
- Input: Compose and read the arguments of a restricted process.
- Expected: The restriction is kept.

## TC-WINDOWS-012 Web front end

- Clause: GoldBull design
- Preconditions: A separated server on a feed pipe, a front end running as NetworkService.
- Input: Log in over WebSocket.
- Expected: The command runs.

## TC-WINDOWS-013 Feed access

- Clause: GoldBull design
- Preconditions: A feed for NetworkService.
- Input: Open it as LocalService; make an instance as NetworkService.
- Expected: Both are refused.

## TC-WINDOWS-014 Feed name taken

- Clause: GoldBull design
- Preconditions: A feed that is open.
- Input: Open a second on the same name.
- Expected: It does not start.

## TC-WINDOWS-015 Feed connection is relayed

- Clause: GoldBull design
- Preconditions: An accepted feed connection and the relay to a network process.
- Input: Disconnect the end the process would get, or wait on it for a client.
- Expected: Both fail: it is the client end of a pair of its own.

## TC-WINDOWS-016 Front end account

- Clause: GoldBull design
- Preconditions: None.
- Input: Accounts that do not exist, SYSTEM, LocalService, SERVICE, LOCAL or groups of many.
- Expected: Each is refused.

## TC-WINDOWS-017 Start without SYSTEM

- Clause: GoldBull design
- Preconditions: A server that runs as LocalService.
- Input: Check the preconditions.
- Expected: It does not start.

## TC-WINDOWS-018 Host key file rights

- Clause: GoldBull design
- Preconditions: SYSTEM; a key file of SYSTEM and the administrators.
- Input: Check it, then grant Users reading.
- Expected: Taken, then refused.

## TC-WINDOWS-019 Writable program folder

- Clause: GoldBull design
- Preconditions: SYSTEM; a folder of files of SYSTEM and the administrators.
- Input: Grant Users writing on a file; name a missing file.
- Expected: Both are refused.

## TC-WINDOWS-020 Job limits

- Clause: GoldBull design
- Preconditions: Windows.
- Input: Make the job of a network process and read its limits.
- Expected: One process, a memory limit, and it ends with the job.

## TC-WINDOWS-021 Channel not inheritable

- Clause: GoldBull design
- Preconditions: Windows.
- Input: Make a pipe pair and read the flags of both ends.
- Expected: Neither is inheritable.

## TC-WINDOWS-022 Restricted process runs

- Clause: GoldBull design
- Preconditions: SYSTEM.
- Input: Start a network process under its token, hand it nothing and read from it.
- Expected: It says hello. A failure reports how variants of the start ended.

## TC-WINDOWS-023 Refusal is reported

- Clause: GoldBull design
- Preconditions: None.
- Input: Say that the identity is refused, with a reason, to the monitor side.
- Expected: The start fails with a message that holds the reason.

## TC-WINDOWS-024 Traversal privilege number

- Clause: GoldBull design
- Preconditions: Windows.
- Input: Look up SeChangeNotifyPrivilege.
- Expected: The number the token check knows it by.
