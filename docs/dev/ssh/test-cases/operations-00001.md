# Test cases: operations of a separated server

Recording, observation, administration, call home and refusals of a server whose connections run in network processes
of their own. The cases are GoldBull design unless a clause is named.

## TC-OPERATIONS-001 A separated server records a session

- Clause: GoldBull design
- Preconditions: A separated server with a recorder that keeps input; a shell whose program says whether its terminal echoes.
- Input: The client types a line, then a secret while the program says echo is off, then a line.
- Expected: The recording holds the output and both lines and not the secret.

## TC-OPERATIONS-002 An observer of a separated session

- Clause: GoldBull design
- Preconditions: A separated server and a logged-in shell.
- Input: Observe the connection in the server's process and let the program write.
- Expected: The observer is given what the client receives.

## TC-OPERATIONS-003 Echo state of a program of an account

- Clause: GoldBull design
- Preconditions: Root; accounts; a terminal shell and a recorder that keeps input.
- Input: Turn echo off, type a secret, turn it on.
- Expected: Neither input nor output of the recording holds the secret.

## TC-OPERATIONS-004 A disconnect ends one network process

- Clause: GoldBull design
- Preconditions: A separated server with two logged-in connections.
- Input: Disconnect one through the server's connections.
- Expected: Its network process ends; the other connection stays.

## TC-OPERATIONS-005 A drain ends every network process

- Clause: GoldBull design
- Preconditions: A separated server with two logged-in connections.
- Input: Drain the server.
- Expected: Both clients are disconnected and no network process is left.

## TC-OPERATIONS-006 A drain ends the processes of held sessions

- Clause: GoldBull design
- Preconditions: Root; accounts with session resume; one live shell and one shell whose connection was lost.
- Input: Stop the server.
- Expected: No process of either session is left, those that ignore a hang-up included.

## TC-OPERATIONS-007 Call home of a separated server

- Clause: RFC 8071 sections 1.4 and 4.1
- Preconditions: A separated server and a listening client.
- Input: The server's caller opens a socket and hands it to the server; the client logs in, leaves and waits again.
- Expected: The login works, keepalives are answered, and the server calls again.

## TC-OPERATIONS-008 No login without proof to an account

- Clause: RFC 4252 section 5.2
- Preconditions: A requirement that allows "none".
- Input: Request "none" with and without an account provider.
- Expected: It succeeds without accounts and fails with them, and the log names the option.

## TC-OPERATIONS-009 A disconnect behind an answer does not overtake it

- Clause: GoldBull design
- Preconditions: The network process's end of the channel to the server's process, and a client that takes an answer slowly.
- Input: The server's process answers an authentication request, asks for a disconnect and closes the channel.
- Expected: The disconnect and the end of the channel are passed on only after the client has the answer.
