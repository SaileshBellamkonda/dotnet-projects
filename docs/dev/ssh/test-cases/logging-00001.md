# Test cases: warnings in the log

Clause ids are requirements of [the transport requirements](../spec/transport.md) (TRN). These cases need a side that
has a logger.

## TC-LOGGING-001 `none` is for debugging

- Clause: TRN-87 (RFC 4251 sections 9.3.1 and 9.3.2)
- Preconditions: A consumer plugs in a `none` cipher and a `none` MAC.
- Input: A connection.
- Expected: A warning is logged when a MAC of `none` is in effect.
