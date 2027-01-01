# SSH tunnels sample

Two SSH servers and an echo server in one process. The client shows:

- local TCP forwarding (the client listens, the server connects),
- remote TCP forwarding (the server listens, the client connects),
- a SOCKS5 server on the client side, spoken to by hand,
- a connection to the second server through the first one as a jump host.

The servers allow forwarding on the loopback network only. See [SSH tunnels](../../../docs/guide/ssh/tunnels.md).

```bash
dotnet run --project samples/Ssh/Tunnels
```

The program ends by itself and exits with 0 when everything held.
