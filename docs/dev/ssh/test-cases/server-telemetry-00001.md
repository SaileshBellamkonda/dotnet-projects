# Test cases: server telemetry

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS) and [the transport requirements](../spec/transport.md) (TRN). Tests run a server on an in-memory carrier and read what it reports. Canary secrets are unique strings the test can search for.

## TC-SRVTEL-001 Telemetry of a connection

- Clause: OPS-70 (GoldBull design)
- Preconditions: Listeners for the activity source and the meter `GoldBull.Ssh.Server`.
- Input: A client connects, authenticates, runs a command and disconnects.
- Expected: Activities and measurements appear under those names.

## TC-SRVTEL-002 Channels and key re-exchange are covered

- Clause: OPS-70 (GoldBull design)
- Preconditions: Listeners for the activity source and the meter `GoldBull.Ssh.Server`.
- Input: On an authenticated connection, a command on a channel and then a key re-exchange.
- Expected: Each adds activities or measurements.

## TC-SRVTEL-003 Secrets in telemetry

- Clause: OPS-71 (GoldBull design)
- Preconditions: Canary password, prompt answer, host key and channel data; all logging at trace level.
- Input: A session that uses them, with failures.
- Expected: No canary appears in any log, span, tag or metric.

## TC-SRVTEL-004 Metric tag values

- Clause: OPS-72 (GoldBull design)
- Preconditions: A meter listener.
- Input: Sessions with many users, hosts, addresses, paths and commands, and a peer offering made up algorithm and
  channel names.
- Expected: No tag holds any of those values, and the made up names appear as `other`.

## TC-SRVTEL-005 Peer text in logs

- Clause: TRN-21 (RFC 4253 section 4.2, RFC 4251 section 9.2); OPS-33 (RFC 5424 section 8.2)
- Preconditions: A peer whose user name, command and disconnect description hold escape sequences and newlines.
- Input: Log them.
- Expected: Every control character is escaped and no record spans two lines.

## TC-SRVTEL-006 Telemetry of the transport and its channels

- Clause: OPS-70 (GoldBull design); OPS-72 (GoldBull design)
- Preconditions: A listener for the meter `GoldBull.Ssh.Protocol`.
- Input: A handshake and a key re-exchange on each side, ones that fail, channels that are opened and closed, and opens
  that are refused, one of a made up type.
- Expected: The durations of the handshake and the re-exchange, the number of open channels and the refused opens are
  measured; the made up type appears as `other`.
