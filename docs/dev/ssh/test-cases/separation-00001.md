# Test cases: network process

The start of the network process of a connection and its first messages are GoldBull design. The cases that start a process run on Linux only. A network process takes the identity of the service account of the server; the cases of that need root and run in a container, and the other cases keep the identity of the test process.

## TC-SEPARATION-001 Fixed descriptors

- Clause: GoldBull design
- Preconditions: An accepted socket and a further inheritable descriptor in the server.
- Input: Start a process.
- Expected: Descriptors 0 to 2 are the null device, 3 is the channel, 4 is the socket, and there is no other.

## TC-SEPARATION-002 Environment

- Clause: GoldBull design
- Preconditions: A server with an environment of its own.
- Input: Start a process.
- Expected: Only the listed variables, with runtime diagnostics off.

## TC-SEPARATION-003 Reaping

- Clause: GoldBull design
- Preconditions: One process that ends and one that waits.
- Input: Kill the waiting one.
- Expected: Both are reaped, with their exit code and signal.

## TC-SEPARATION-004 Arguments

- Clause: GoldBull design
- Preconditions: Arguments with and without the marker.
- Input: Run as a network process.
- Expected: Without the marker nothing is done; with it, incomplete arguments are refused.

## TC-SEPARATION-005 Same names

- Clause: GoldBull design
- Preconditions: Monitor and network process built alike.
- Input: Start check.
- Expected: Accepted.

## TC-SEPARATION-006 Extra name

- Clause: GoldBull design
- Preconditions: A network process with one more subsystem.
- Input: Start check.
- Expected: Refused, naming the subsystem.

## TC-SEPARATION-007 Missing name

- Clause: GoldBull design
- Preconditions: A monitor with one more subsystem.
- Input: Start check.
- Expected: Refused, naming the subsystem.

## TC-SEPARATION-008 Version and build

- Clause: GoldBull design
- Preconditions: A hello of another version or build.
- Input: Accept it.
- Expected: Refused and not answered.

## TC-SEPARATION-009 No diagnostic socket

- Clause: GoldBull design
- Preconditions: A running network process.
- Input: Look for the diagnostic socket of the runtime.
- Expected: There is none.

## TC-SEPARATION-010 Start of a separated server that differs

- Clause: GoldBull design
- Preconditions: A separated server whose network process has one more subsystem.
- Input: Start the server.
- Expected: The start fails, naming the subsystem.

## TC-SEPARATION-011 No connection for a caller

- Clause: GoldBull design
- Preconditions: A started separated server.
- Input: Serve a carrier handed to the server.
- Expected: Not supported; no connection is listed.

## TC-SEPARATION-012 Spent send window

- Clause: GoldBull design
- Preconditions: A send window of which everything is taken.
- Input: Ask for more, then grant; or close the stream.
- Expected: The sender waits for credit and takes at most what was granted; a closed stream fails it.

## TC-SEPARATION-013 Credit never sent

- Clause: GoldBull design
- Preconditions: A send window with two bytes on their way.
- Input: Grant three bytes, then none, then two.
- Expected: Only the last is taken.

## TC-SEPARATION-014 Data beyond the window

- Clause: GoldBull design
- Preconditions: A full receive window, and one whose data has ended.
- Input: One more byte to each.
- Expected: Refused.

## TC-SEPARATION-015 Credit after reading

- Clause: GoldBull design
- Preconditions: A receive window holding less than its size, then ended.
- Input: Read it in two parts.
- Expected: Credit is given once half of the window is read, and the end follows the data.

## TC-SEPARATION-016 Replies out of order

- Clause: GoldBull design
- Preconditions: Two requests sent over the channel.
- Input: Replies in the other order and a message nothing asked for.
- Expected: Each request gets its reply, and the other message goes to the handler.

## TC-SEPARATION-017 Monitor gone

- Clause: GoldBull design
- Preconditions: A request that waits for its reply.
- Input: Close the monitor's end.
- Expected: The request and any later one fail.

## TC-SEPARATION-018 Last reply of a request

- Clause: GoldBull design
- Preconditions: A reply of each kind.
- Input: Each reply type.
- Expected: KexSend, AuthContinue and KeyEntry are followed by more; any other ends the request.

## TC-SEPARATION-019 Login through the monitor

- Clause: GoldBull design
- Preconditions: A monitor that ran the key exchange.
- Input: A publickey signature over its session identifier, then a host key proof.
- Expected: Success for the user, and a proof.

## TC-SEPARATION-020 Replayed signature

- Clause: GoldBull design
- Preconditions: A monitor that ran the key exchange.
- Input: A publickey signature over another session identifier.
- Expected: Failure; nobody is logged in.

## TC-SEPARATION-021 Login without proof

- Clause: GoldBull design
- Preconditions: A publickey query that was accepted.
- Input: A request that only a logged in connection may make.
- Expected: The network process is ended and nothing is answered.

## TC-SEPARATION-022 Request before the key exchange

- Clause: GoldBull design
- Preconditions: A monitor that took the hello.
- Input: An authentication, session or exchange request.
- Expected: The network process is ended.

## TC-SEPARATION-023 Password, prompts and host-based

- Clause: GoldBull design
- Preconditions: A monitor that ran the key exchange.
- Input: Passwords, a prompt answer, and a host-based signature over another session.
- Expected: Only the right password and answer log in.

## TC-SEPARATION-024 Method continuation

- Clause: GoldBull design
- Preconditions: A method that waits for a message.
- Input: Its message, or one numbered as an authentication request.
- Expected: The message logs in; the request number ends the connection.

## TC-SEPARATION-025 Exchange message sent twice

- Clause: GoldBull design
- Preconditions: An exchange that waits for the client.
- Input: Two exchange messages at once.
- Expected: The network process is ended.

## TC-SEPARATION-026 Limit of the first key exchange

- Clause: GoldBull design
- Preconditions: A monitor that took the hello.
- Input: No finished exchange within the handshake limit, and a finished one.
- Expected: The unfinished one is disconnected; the finished one goes on past the limit.

## TC-SEPARATION-027 Request after the monitor closed

- Clause: GoldBull design
- Preconditions: A monitor that gave the connection up.
- Input: A request that was on its way.
- Expected: It is dropped: no kill, record or counted attempt.

## TC-SEPARATION-028 Change to an empty password

- Clause: GoldBull design
- Preconditions: A password login in the monitor.
- Input: The right password, a change and an empty new one.
- Expected: A new password is asked for; nobody is logged in.

## TC-SEPARATION-029 Large round of prompts

- Clause: GoldBull design
- Preconditions: A method that asks twenty long prompts.
- Input: A keyboard-interactive request and its answers.
- Expected: Every prompt arrives and the answers log in.

## TC-SEPARATION-030 Session in the monitor

- Clause: GoldBull design
- Preconditions: A logged in connection with a command handler.
- Input: A session and an exec request.
- Expected: The output, the exit status and the close arrive; the client's close ends the session.

## TC-SEPARATION-031 Stream never issued

- Clause: GoldBull design
- Preconditions: A logged in connection.
- Input: Data for an identifier the monitor never issued.
- Expected: The network process is ended.

## TC-SEPARATION-032 Data beyond the window

- Clause: GoldBull design
- Preconditions: A session without a program.
- Input: More data than the window.
- Expected: The network process is ended.

## TC-SEPARATION-033 Channel a policy denies

- Clause: GoldBull design
- Preconditions: A policy that denies session channels.
- Input: A request to open a session.
- Expected: It is refused and the connection goes on.

## TC-SEPARATION-034 Forwarding the server does not serve

- Clause: GoldBull design
- Preconditions: No protocol of the requested name.
- Input: A connect and a listen request.
- Expected: Both are refused.

## TC-SEPARATION-035 Authorization for the network process

- Clause: GoldBull design
- Preconditions: A registered channel request handler and a policy.
- Input: Requests to authorize registered and unregistered names.
- Expected: Only what is registered and allowed is allowed.

## TC-SEPARATION-036 Many small data messages

- Clause: GoldBull design
- Preconditions: A receive window.
- Input: Thousands of messages of one byte.
- Expected: They are held together and read together.

## TC-SEPARATION-037 Accepted connections over the limit

- Clause: GoldBull design
- Preconditions: A listener and a limit of one forwarded channel.
- Input: Three connections; the channel of the first is closed before its pump ends.
- Expected: The second is closed at once; the third is carried once the first pump ends.

## TC-SEPARATION-038 Accepted connections at the end

- Clause: GoldBull design
- Preconditions: A carried connection whose target does not end.
- Input: The network process goes.
- Expected: The monitor returns only once the connection is done.

## TC-SEPARATION-039 Own session handler under a limiting key

- Clause: GoldBull design
- Preconditions: A session handler under a channel type of its own.
- Input: A request to authorize it, under a plain login and under a key that limits sessions.
- Expected: Allowed for the plain login, refused for the limiting key.

## TC-SEPARATION-040 Command over a relayed carrier

- Clause: GoldBull design
- Preconditions: A started separated server whose listener accepts carriers that are no sockets.
- Input: A public key login and a command.
- Expected: The login succeeds and the command's output reaches the client.

## TC-SEPARATION-041 Command over an accepted socket

- Clause: GoldBull design
- Preconditions: A started separated server that listens on a loopback port.
- Input: A public key login and a command.
- Expected: The login succeeds and the command's output reaches the client.

## TC-SEPARATION-042 Network process with a host key

- Clause: GoldBull design
- Preconditions: A network process whose registration holds a host key.
- Input: Start it.
- Expected: It leaves before its hello, having made no key.

## TC-SEPARATION-043 Killed process group

- Clause: GoldBull design
- Preconditions: A started process that started another.
- Input: Kill it.
- Expected: Both end.

## TC-SEPARATION-044 Group of an ended process

- Clause: GoldBull design
- Preconditions: A process that left another running.
- Input: It ends by itself.
- Expected: What it left is killed.

## TC-SEPARATION-045 Idle session in the monitor

- Clause: GoldBull design
- Preconditions: A session with a program and a channel idle limit.
- Input: Let the limit pass.
- Expected: The monitor closes the stream and ends the program.

## TC-SEPARATION-046 Idle forwarded connection in the monitor

- Clause: GoldBull design
- Preconditions: A forwarded connection and a forwarding idle limit.
- Input: Let the limit pass.
- Expected: The monitor closes the stream and the connection to the target.

## TC-SEPARATION-047 Idle connection in the monitor

- Clause: GoldBull design
- Preconditions: A login and a connection idle limit.
- Input: Let the limit pass.
- Expected: The monitor disconnects, with that as its own reason.

## TC-SEPARATION-048 Own reason of the monitor

- Clause: GoldBull design
- Preconditions: A login.
- Input: Data for a stream never issued.
- Expected: The reason is a protocol error and none is reported.

## TC-SEPARATION-049 Reason of the network process

- Clause: GoldBull design
- Preconditions: A login.
- Input: The process says it disconnects, with a reason.
- Expected: The reason is reported only; the monitor has none of its own.

## TC-SEPARATION-050 Idle streams of a process that does not read

- Clause: GoldBull design
- Preconditions: A session with a program, a forwarded connection and their idle limits.
- Input: The process stops reading and the limits pass.
- Expected: The program and the connection to the target end, and the monitor ends the connection.

## TC-SEPARATION-051 Killed network process

- Clause: GoldBull design
- Preconditions: Two connections to a separated server, one running a command.
- Input: Kill the network process of the first.
- Expected: The first connection and its program end, the second goes on, and the end is audited with the exit code.

## TC-SEPARATION-052 Client that leaves

- Clause: GoldBull design
- Preconditions: A connection to a separated server.
- Input: The client disconnects.
- Expected: No abnormal end is audited.

## TC-SEPARATION-053 Network process that cannot start

- Clause: GoldBull design
- Preconditions: A server whose program is gone after the start.
- Input: Connect, then put the program back and connect.
- Expected: The first connection is closed and audited, the second is served.

## TC-SEPARATION-054 Network process that says nothing

- Clause: GoldBull design
- Preconditions: A program that never says hello, and a start limit.
- Input: Connect.
- Expected: The connection is closed and audited.

## TC-SEPARATION-055 Network processes over the limit

- Clause: GoldBull design
- Preconditions: A limit of one network process.
- Input: Connect twice, then again after the first has left.
- Expected: The second is closed without a process and audited; the third is served.

## TC-SEPARATION-056 Signature of another session

- Clause: GoldBull design
- Preconditions: A login that needs a public key and a password.
- Input: A signature over another session identifier, then a session.
- Expected: The attempt fails, the session ends the connection with an audit record, and nobody is logged in.

## TC-SEPARATION-057 Login without proof

- Clause: GoldBull design
- Preconditions: The same login.
- Input: A query of a key, then a session.
- Expected: The connection ends with an audit record.

## TC-SEPARATION-058 Skipped method

- Clause: GoldBull design
- Preconditions: The same login.
- Input: A password, then a public key, then a session.
- Expected: The order is not met, the connection ends with an audit record.

## TC-SEPARATION-059 Request out of state

- Clause: GoldBull design
- Preconditions: No key exchange.
- Input: An authentication.
- Expected: The connection ends with an audit record.

## TC-SEPARATION-060 Oversized request

- Clause: GoldBull design
- Preconditions: A key exchange.
- Input: A header that names a body longer than its type may be.
- Expected: The connection ends with an audit record.

## TC-SEPARATION-061 Stream never issued

- Clause: GoldBull design
- Preconditions: A login.
- Input: Data for a stream the monitor never issued.
- Expected: The connection ends with an audit record.

## TC-SEPARATION-062 Another user after login

- Clause: GoldBull design
- Preconditions: A login.
- Input: An authentication for another user.
- Expected: The connection ends with an audit record and the other user appears in none.

## TC-SEPARATION-063 Report of the network process

- Clause: GoldBull design
- Preconditions: A login and an audit sink.
- Input: A report with a field of the name of the monitor's mark.
- Expected: It is recorded as reported and the mark stays.
