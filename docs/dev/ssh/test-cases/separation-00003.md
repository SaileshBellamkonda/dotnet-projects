# Test cases: requests of the server and telemetry of the network process

What the server's code asks of a client goes through the network process, and what that process measures is brought to
the server's process. Both are GoldBull design; the request itself is that of RFC 4254 section 4. The cases run over one
process and over two where the server's test authority says so.

## TC-SEPARATION-101 A request of the server is answered

- Clause: RFC 4254 section 4
- Preconditions: A logged-in client with a handler for the request.
- Input: The server's code sends the client a global request with data and asks for a reply.
- Expected: The client is given the name and the data, and its answer and data come back.

## TC-SEPARATION-102 A request the client does not know

- Clause: RFC 4254 section 4
- Preconditions: A logged-in client.
- Input: The server's code sends a request of a name the client has no handler for.
- Expected: The reply is a failure.

## TC-SEPARATION-103 Request without a reply

- Clause: RFC 4254 section 4
- Preconditions: A logged-in client.
- Input: A request without a reply and then one with a reply.
- Expected: The client is given both, and the answer the server gets is that of the second.

## TC-SEPARATION-104 A request no packet carries

- Clause: GoldBull design
- Preconditions: A logged-in client.
- Input: A request with more data than a packet takes, then a small one.
- Expected: The first is refused as an argument; the second is answered.

## TC-SEPARATION-105 Many requests at once

- Clause: RFC 4254 section 4
- Preconditions: A logged-in client.
- Input: More requests at once than the monitor keeps open.
- Expected: Every one is answered with its own data.

## TC-SEPARATION-106 A request after the client left

- Clause: GoldBull design
- Preconditions: A connection the client ended.
- Input: The server's code sends a request.
- Expected: It fails as on a connection that has ended.

## TC-SEPARATION-107 An answer to no request

- Clause: GoldBull design
- Preconditions: A logged-in connection with no request of the server open.
- Input: The network process sends an answer to a global request.
- Expected: The connection ends as for a request out of state.

## TC-SEPARATION-108 What the network process measured

- Clause: GoldBull design
- Preconditions: A server with a listener on its telemetry.
- Input: A client logs in and runs a command.
- Expected: Where the network process is a process of its own, the spans of the channel and of the session are marked as
  reported; those of the accept and of the authentication are the server process's own and are not.

## TC-SEPARATION-109 A reported measurement is bounded

- Clause: GoldBull design
- Preconditions: None.
- Input: A measurement with an unknown channel type, an unknown error type, a duration of over a year, and places beyond
  the lists.
- Expected: The unknown type is not sent, the error is counted as other, the duration is cut to a day and a place beyond
  a list is refused.

## TC-SEPARATION-110 The host key of a file

- Clause: GoldBull design
- Preconditions: A private key file, plain or encrypted.
- Input: Add the host key by its file.
- Expected: The key of the file is the host key, and the file is one the start check looks at.

## TC-SEPARATION-111 A host key file that is not there

- Clause: GoldBull design
- Preconditions: No file at the path.
- Input: Make the host keys of the server.
- Expected: The failure names the file.

## TC-SEPARATION-112 A host key file that others can read

- Clause: GoldBull design
- Preconditions: A host key added by a file that others can read.
- Input: Check the preconditions.
- Expected: That file is named.

## TC-SEPARATION-113 A second host key file under one name

- Clause: GoldBull design
- Preconditions: A host key file that others can read.
- Input: Add it, and then another file under the same owner and name; check the preconditions.
- Expected: The key of the first file is the host key, and that file is named.

## TC-SEPARATION-114 Requests of the server in quick succession

- Clause: GoldBull design
- Preconditions: A logged-in client with a handler for the request.
- Input: Thousands of requests of the server, one after another.
- Expected: Every one is answered and the connection stays.

## TC-SEPARATION-115 A request given up while the network process does not read

- Clause: GoldBull design
- Preconditions: A network process that reads nothing, one request being written and one waiting behind it.
- Input: Cancel both, then read and ask again.
- Expected: Both end as cancelled at once. The one that was being written arrives whole, the one that waited is never
  sent, and the next is answered.

## TC-SEPARATION-116 A message body that grows

- Clause: GoldBull design
- Preconditions: Bytes in a buffer for a message body.
- Input: Ask for more room than it has.
- Expected: The old buffer holds nothing of them.

## TC-SEPARATION-117 A host key file of the builder that is not protected

- Clause: GoldBull design
- Preconditions: Root; a host key added by a file that another account owns, or that others can read.
- Input: Check the preconditions.
- Expected: That file is named.
