# SSH

SSH-2 client and server libraries for .NET 10, with SFTP, forwarding, carriers, audit and server administration,
written from published specifications. The targets are linux-x64 and win-x64, with native AOT.

⚠️ The libraries are under development: no package is published, and the APIs can still change. Use them from source.

## Pages

| Task | Page |
|---|---|
| Connect, run commands, pool and reconnect | [SSH client connections](client.md) |
| Host a server | [SSH server](server.md) |
| Run each user's sessions as their operating system account | [SSH server with operating system accounts](accounts.md) |
| Transfer files | [SFTP over SSH](sftp.md) |
| Forward ports, jump through hosts, forward X11 | [SSH tunnels](tunnels.md) |
| Run SSH through a proxy, TLS or a WebSocket | [SSH carriers](carriers.md) |
| Keys, host key trust, signers and the agent | [SSH keys and identity](identity.md) |
| Audit, policy, recording, administration, resume | [SSH operations](operations.md) |
| Add an algorithm, a sink or a subsystem | [Extending SSH](extensibility.md) |
| Draft features and their diagnostic ids | [Experimental SSH features](experimental.md) |
| Generate keys, transfer files and serve from a shell | [SSH command-line tool](cli.md) |

## Samples

Console programs that run a server and a client on the loopback address, and two extension libraries.

| Sample | Shows |
|---|---|
| `samples/Ssh/QuickStart` | A server with public key login and a client that runs a command |
| `samples/Ssh/Middleware` | Middleware on both sides: logging, a limit, refused commands and their audit |
| `samples/Ssh/Sftp` | Upload, listing and download under path rules |
| `samples/Ssh/Tunnels` | Local, remote, SOCKS5 and jump host forwarding |
| `samples/Ssh/CertificatesAndSigners` | User and host certificates and a signer of your own |
| `samples/Ssh/AuditAndRecording` | A chained audit trail, its verification and session recording |
| `samples/Ssh/ThirdPartyExtension` | A library that adds a cipher, a subsystem, forwarding, an audit sink and middleware |
| `samples/Ssh/BouncyCastleAlgorithms` | A library that adds a cipher on the primitives of another package |

## Algorithms

The libraries use only what the .NET class library provides:

- Key exchange: ECDH on nistp256, nistp384 and nistp521, and the ML-KEM hybrids where the platform has ML-KEM.
- Host and user keys: ECDSA on those curves, and RSA with SHA-2.
- Ciphers: AES-GCM where the platform has it, and AES-CTR with `hmac-sha2-256` or `hmac-sha2-512`.
- Compression: none by default; [delayed compression](delayed-compression.md) is opt-in.

Some common algorithms are not built in, because .NET has no primitive for them and the libraries write none of their
own:

- `curve25519-sha256` and curve448 key exchange.
- Ed25519 and Ed448 keys and signatures.
- Finite-field Diffie-Hellman, fixed groups and group exchange. This includes `diffie-hellman-group14-sha256`, which
  RFC 9142 makes mandatory, so a peer that offers only finite-field methods cannot connect.
- sntrup761, ChaCha20-Poly1305 and Scloud+.

The package `GoldBull.Ssh.Algorithms.BouncyCastle` adds curve25519, finite-field Diffie-Hellman and Ed25519 on the
primitives of BouncyCastle. A peer that offers only the other algorithms of this list needs a plug-in of your own. See
[Extending SSH](extensibility.md#algorithms-from-another-library).

## Limits

- Not in scope: SSH-1, SCP, and forwarding of UDP, Unix sockets and tun devices. No RFC or Internet-Draft specifies the
  last four of these.
- Private key files are read in the PKCS#8 text form only, and the known-hosts and authorized-keys files use a format of
  our own.
- Some features are our own designs and work only between GoldBull peers: see
  [SSH operations](operations.md#our-own-designs) and [SSH carriers](carriers.md).
- CI has built and tested the terminal handler and the named pipes of the broker and the agent on Windows Server 2022.
- ⚠️ The server's separated mode, in which the network side of a connection runs in a process of its own, has run on
  Windows Server 2022 in CI only. On Windows,
  [operating system accounts](accounts.md#windows), which use it, are new.
- [X11 forwarding](tunnels.md#x11) has no peer check for the client's TCP displays, and writes an authority file only with
  operating system accounts.
- The libraries were written from specifications, without the source or documentation of any SSH implementation. This
  cannot be certified as a clean room: the AI models used on the work were trained on public code that very likely
  includes SSH implementations. The contributor documentation (`docs/dev/ssh/README.md`) says what was done about it.
