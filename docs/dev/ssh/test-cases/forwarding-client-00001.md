# Test cases: forwarding from a client

Clause ids are requirements and gaps of [the forwarding requirements](../spec/forwarding.md). These cases check what our client reports when it asks a server to forward. The other forwarding cases are in [TCP forwarding and jump hosts](forwarding-tcp-00001.md).

## TC-FWDCLIENT-001 Forwarding request refused

- Clause: FWD-10 (GoldBull design); GoldBull design
- Preconditions: A server that denies forwarding.
- Input: The client asks for a forwarding.
- Expected: The call fails with a clear error; the session stays usable.
