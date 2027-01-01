# Test cases: warnings in the log

Clause ids are requirements of [the transport requirements](../spec/transport.md) (TRN). These cases need a side that
has a logger.

## TC-LOGGING-001 `none` is for debugging

- Clause: TRN-87 (RFC 4251 sections 9.3.1 and 9.3.2)
- Preconditions: A consumer plugs in a `none` cipher and a `none` MAC.
- Input: A connection.
- Expected: A warning is logged when a MAC of `none` is in effect.

## TC-LOGGING-002 A filter rewrites or drops a disconnect description

- Clause: TRN-85 (RFC 4251 section 9.2); GoldBull design: the filter of peer text
- Preconditions: No filter; one that drops; one that rewrites; two in a chain.
- Input: A DISCONNECT with a description.
- Expected: The record keeps its reason code and holds what the filters leave, cut and escaped. Without a filter it is
  unchanged. The caller still gets the description of the peer.

## TC-LOGGING-003 A filter that throws

- Clause: GoldBull design: the filter of peer text
- Preconditions: A filter that throws.
- Input: A DISCONNECT with a description.
- Expected: The record holds no text of the peer, one warning names the type of the error, and the connection ends with
  the reason of the peer.

## TC-LOGGING-004 Every logged text of a peer is filtered

- Clause: GoldBull design: the filter of peer text
- Preconditions: A server side with a logger, a debug listener and a filter.
- Input: An identification line, a DEBUG message and a request for an unknown service.
- Expected: The filter is asked for the software version, the debug text and the service name. The log text of the debug
  message is filtered and its terminal text is not.

## TC-LOGGING-005 A filter belongs to its client

- Clause: GoldBull design: the filter of peer text
- Preconditions: A filter added to a client, by instance or factory; one added to a client of another name; one removed.
- Input: A DISCONNECT with a description.
- Expected: Only the filter of the connecting client applies.

## TC-LOGGING-006 A filter of a server

- Clause: GoldBull design: the filter of peer text
- Preconditions: A server with a filter.
- Input: A client that disconnects with a description.
- Expected: The server logs the reason and none of the description.
