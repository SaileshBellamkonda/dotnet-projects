# Test cases: front ends of a separated server

A web server or a listener of its own takes the clients and passes each connection to the server on a Unix domain
socket, which is GoldBull design (unix(7)). The cases that need root run in a container, through the script for the root
tests.

## TC-FRONTEND-001 Handed carrier without the switch

- Clause: GoldBull design
- Preconditions: A separated server.
- Input: Hand it a carrier through the relay and through the carrier server.
- Expected: Both are refused and the message says why.

## TC-FRONTEND-002 Listened carrier that is no socket

- Clause: GoldBull design
- Preconditions: A separated server with an in-memory listener.
- Input: Connect.
- Expected: The connection is closed and nothing is served.

## TC-FRONTEND-003 Handed carrier with the switch

- Clause: GoldBull design
- Preconditions: A separated server that pumps in-process carriers.
- Input: Hand it a carrier, log in and run a command.
- Expected: The command runs and the relay ends with the connection.

## TC-FRONTEND-004 Carrier layer

- Clause: GoldBull design
- Preconditions: A separated server with a carrier layer.
- Input: Start it.
- Expected: It does not start and names the layer.

## TC-FRONTEND-005 Custom listener with sockets

- Clause: GoldBull design
- Preconditions: A listener of the application whose carriers are sockets.
- Input: Log in.
- Expected: The socket is handed over and the command runs.

## TC-FRONTEND-006 Feed without separation

- Clause: GoldBull design
- Preconditions: A server in one process with the feed listener.
- Input: Start it.
- Expected: It does not start.

## TC-FRONTEND-007 Login over the feed

- Clause: GoldBull design
- Preconditions: A feed and a relay that reports an address.
- Input: Log in and run a command.
- Expected: It works. The address is audited as reported and no event has it as the client address.

## TC-FRONTEND-008 Restriction by address over the feed

- Clause: GoldBull design
- Preconditions: A key restricted to the reported address.
- Input: Log in over the feed.
- Expected: The login is refused.

## TC-FRONTEND-009 Feed limit

- Clause: GoldBull design
- Preconditions: A feed that allows one connection.
- Input: Open two.
- Expected: The second is closed.

## TC-FRONTEND-010 Address header

- Clause: GoldBull design
- Preconditions: A header with no address, an IPv4 or an IPv6 address, followed by a byte.
- Input: Read it.
- Expected: The address is given back and the byte is left.

## TC-FRONTEND-011 Bytes that are no header

- Clause: GoldBull design
- Preconditions: Wrong first bytes, version or address family.
- Input: Read them.
- Expected: They are refused.

## TC-FRONTEND-012 Peer of the feed

- Clause: GoldBull design
- Preconditions: A server as root with a feed.
- Input: Connect as root, as another account and as the front end account.
- Expected: Root is closed, the other account cannot connect, the front end stays connected.

## TC-FRONTEND-013 Front end as root

- Clause: GoldBull design
- Preconditions: A process as root.
- Input: Relay a carrier.
- Expected: It is refused.

## TC-FRONTEND-014 Folder of the feed

- Clause: GoldBull design
- Preconditions: A server as root and a folder that others can write.
- Input: Start it.
- Expected: It does not start.

## TC-FRONTEND-015 Web server as front end

- Clause: GoldBull design
- Preconditions: A web server of its own account and a server as root.
- Input: Log in over WebSocket and run a command.
- Expected: The command runs and the web server is not root.

## TC-FRONTEND-016 Denied network over the feed

- Clause: GoldBull design
- Preconditions: A feed and a list of denied networks.
- Input: Log in over the feed.
- Expected: The login is refused.

## TC-FRONTEND-017 User id of the front end

- Clause: GoldBull design
- Preconditions: A server as root; the front end account has the user id of the network processes.
- Input: Start it, by the name and by a second name.
- Expected: It does not start.

## TC-FRONTEND-018 Client that stops reading

- Clause: GoldBull design
- Preconditions: A relay whose client takes no more.
- Input: The server writes and closes.
- Expected: The relay ends within its bound.
