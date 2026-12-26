# Test cases: identity of the network process

A network process takes the identity of the service account before it reads anything, which is GoldBull design. The
cases that need root run in a container, through the script for the root tests.

## TC-SEPARATION-064 Identity of every thread

- Clause: GoldBull design
- Preconditions: A server as root.
- Input: Start a network process.
- Expected: Every thread has the ids of the service account, no other group and no capability.

## TC-SEPARATION-065 Separated server as root

- Clause: GoldBull design
- Preconditions: A server as root and a service account.
- Input: Log in and run a command.
- Expected: The command runs and the network process is the service account.

## TC-SEPARATION-066 Skipped step

- Clause: GoldBull design
- Preconditions: The status of a thread with one step missing.
- Input: Look at it.
- Expected: The field is named.

## TC-SEPARATION-067 No new privileges missing

- Clause: GoldBull design
- Preconditions: A process not started by the launcher.
- Input: Give it an account.
- Expected: It ends with the exit code of a refused identity.

## TC-SEPARATION-068 Failed proof

- Clause: GoldBull design
- Preconditions: A process that keeps an inheritable capability.
- Input: Connect.
- Expected: The connection closes, is audited, and the server still serves.

## TC-SEPARATION-069 Start without root

- Clause: GoldBull design
- Preconditions: A separated server without root.
- Input: Start it.
- Expected: It does not start and says why.

## TC-SEPARATION-070 Start on a protected system

- Clause: GoldBull design
- Preconditions: Root, the account, the service file and protected files.
- Input: Check the preconditions.
- Expected: Nothing is refused.

## TC-SEPARATION-071 Account and service file

- Clause: GoldBull design
- Preconditions: A missing, privileged or `nobody` account, one with a borrowed or shared primary group or a further group; a missing, writable or wrongly named service file, or a folder.
- Input: Check the preconditions.
- Expected: Each has its own message.

## TC-SEPARATION-072 Unprotected files

- Clause: GoldBull design
- Preconditions: A program, folder, link target, assembly or host key that others can change or read, or that is missing.
- Input: Check the preconditions.
- Expected: Each is refused and named.

## TC-SEPARATION-073 Refused start

- Clause: GoldBull design
- Preconditions: A missing account.
- Input: Start the server.
- Expected: It does not start.

## TC-SEPARATION-074 Descriptors of two processes

- Clause: GoldBull design
- Preconditions: The server holds an inheritable file and two clients.
- Input: Start two processes.
- Expected: Each shares only its client socket with the server and no socket or pipe with the other.

## TC-SEPARATION-075 Same account

- Clause: GoldBull design
- Preconditions: A network process.
- Input: Open its environment, descriptors and memory as the service account, and signal it.
- Expected: Opening is refused. Signalling works, which is an accepted limit.

## TC-SEPARATION-076 File beside the program

- Clause: GoldBull design
- Preconditions: An application folder with one file that others can change, directly or through a link, or more files than the limit.
- Input: Check the preconditions.
- Expected: The start is refused and the file or folder named.

## TC-SEPARATION-077 File of the runtime

- Clause: GoldBull design
- Preconditions: A `dotnet app.dll` command with a writable file in the runtime beside `dotnet`.
- Input: Check the preconditions.
- Expected: The file is named.

## TC-SEPARATION-078 Link through an open folder

- Clause: GoldBull design
- Preconditions: A link in a protected folder to a link in an open one that leads to a protected file.
- Input: Check the preconditions.
- Expected: The open folder is named.

## TC-SEPARATION-079 Not a regular file

- Clause: GoldBull design
- Preconditions: A folder named as host key file.
- Input: Check the preconditions.
- Expected: It is refused.

## TC-SEPARATION-080 Runtime folder

- Clause: GoldBull design
- Preconditions: A runtime folder that is missing, a file or writable by others.
- Input: Check the preconditions.
- Expected: The start is refused.

## TC-SEPARATION-081 Linked program

- Clause: GoldBull design
- Preconditions: A link to a program beside which a file can be changed by others.
- Input: Check the preconditions.
- Expected: That file is named.

## TC-SEPARATION-082 Files without an allowed subsystem

- Clause: GoldBull design
- Preconditions: A logged-in connection that was allowed no file subsystem.
- Input: Ask for a file operation.
- Expected: It is refused.
