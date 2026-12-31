# Test cases: middleware in the test kit

"GoldBull design" marks behaviour of our own. The fake server is the one of the SSH testing package, with a callback that configures its server builder. The native AOT publish of the smoke host is checked by publishing it and comparing its output, not by a case of this document.

## TC-MWKIT-001 A middleware in the fake server

- Clause: GoldBull design
- Preconditions: A fake server started with a callback that registers a command middleware, and a scripted command.
- Input: A client runs the command.
- Expected: The middleware is called once and the command gives its scripted answer.

## TC-MWKIT-002 A refusal in the fake server

- Clause: GoldBull design
- Preconditions: As TC-MWKIT-001, with a middleware that does not call `next`.
- Input: Run the command.
- Expected: The request fails and the fake server lists no run command.

## TC-MWKIT-003 No callback changes nothing

- Clause: GoldBull design
- Preconditions: A fake server started without a callback.
- Input: Log in and run a scripted command.
- Expected: Both succeed.

## TC-MWKIT-004 Fake servers are separate

- Clause: GoldBull design
- Preconditions: Two fake servers, one with a refusing middleware.
- Input: Run the same command on both.
- Expected: Only the one with the middleware refuses.

## TC-MWKIT-005 Server and client middleware in one run

- Clause: GoldBull design
- Preconditions: Connection, login and command middleware ordered by the builder on the fake server, and connect and operation middleware on a client, all writing to one list.
- Input: Connect and run a command.
- Expected: Every middleware appears once per event, a session open counting as an operation, and the server's appear in the order connection, login, command.
