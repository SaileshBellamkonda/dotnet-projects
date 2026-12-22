# Test cases: server request handlers

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers. Unless a case says otherwise, the server listens on a loopback carrier with no handler. The cases of listening and connections are in [server](server-00001.md).

## TC-SRVHANDLER-001 Request without a handler

- Clause: GoldBull design; CON-20 (RFC 4254 section 5.4); CON-2 (RFC 4254 section 4)
- Preconditions: Authentication only.
- Input: `pty-req`, `shell`, `exec`, `subsystem` and a global request.
- Expected: Failure replies; no disconnect.

## TC-SRVHANDLER-002 Handler exception closes only its channel

- Clause: GoldBull design
- Preconditions: A session handler that throws mid session.
- Input: Two open channels.
- Expected: The faulty channel is closed without `exit-status`; the other channel continues.

## TC-SRVHANDLER-003 Handlers run concurrently

- Clause: GoldBull design
- Preconditions: Several channels with slow handlers.
- Input: Requests on each.
- Expected: No handler blocks reading of the connection.

## TC-SRVHANDLER-004 Subsystem served as a stream

- Clause: the extension contract section of the connection requirements; CON-14 (RFC 4254 section 5.3); GoldBull design
- Preconditions: A consumer subsystem.
- Input: A client opens it.
- Expected: The handler reads and writes a byte stream and sees end of stream on EOF.
