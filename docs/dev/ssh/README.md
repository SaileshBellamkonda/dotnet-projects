# SSH libraries

The `ssh` product (`src/ssh/`, tests in `test/ssh/`, namespace `GoldBull.Ssh`) is a set of SSH-2 client and server
libraries written from published specifications. The client, the server, SFTP, forwarding, the carriers, audit and the
operations features are implemented, and every library is packable. It is not yet released. Windows code runs in the
`windows-x64` job of CI, that of the [separated mode](separation.md) as the system account too; operating system accounts
on a Windows domain are tried by hand with [the domain checklist](windows-domain-checklist.md). The
[usage guide](../../guide/ssh/index.md) says how to use the libraries and what their limits are.

| Project | Holds | References |
|---|---|---|
| `Ssh.Abstractions` | contracts and models that both sides share | no project |
| `Ssh.Protocol` | the code both sides run | `Ssh.Abstractions` |
| `Ssh.Client.Abstractions` | client contracts and models | `Ssh.Abstractions` |
| `Ssh.Client` | the client | `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Server.Abstractions` | server contracts and models | `Ssh.Abstractions` |
| `Ssh.Server` | the server | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.Server.Accounts` | operating system accounts for the server, Linux and Windows | `Ssh.Protocol`, `Ssh.Server.Abstractions`, `Ssh.Server` |
| `Ssh.Sftp.Abstractions` | SFTP contracts and models, all experimental | `Ssh.Abstractions` |
| `Ssh.Sftp.Protocol` | the SFTP packet codec, experimental | `Ssh.Sftp.Abstractions` |
| `Ssh.Sftp.Client` | the SFTP client, experimental | `Ssh.Sftp.Protocol`, `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Sftp.Server` | the SFTP server, experimental | `Ssh.Sftp.Protocol`, `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.Tunnels.Tcp` | local and remote TCP forwarding, jump hosts | `Ssh.Protocol` |
| `Ssh.Tunnels.Socks5` | SOCKS5 dynamic forwarding | `Ssh.Protocol` |
| `Ssh.Tunnels.HttpConnect` | HTTP CONNECT forwarding | `Ssh.Protocol` |
| `Ssh.Tunnels.X11` | X11 forwarding | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.Carriers.Proxy` | connections through an outbound proxy | `Ssh.Protocol` |
| `Ssh.Carriers.Tls` | SSH over TLS | `Ssh.Protocol` |
| `Ssh.Carriers.WebSocket` | SSH over WebSocket | `Ssh.Abstractions` |
| `Ssh.Carriers.ProxyProtocol` | the PROXY protocol | `Ssh.Abstractions` |
| `Ssh.Carriers.CallHome` | [SSH call home](call-home.md) | `Ssh.Abstractions`, `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Agent` | the SSH agent protocol and agent forwarding | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.Authentication.Gssapi` | GSS-API authentication and key exchange | `Ssh.Protocol`, `Ssh.Client.Abstractions`, `Ssh.Server.Abstractions` |
| `Ssh.Certificates.X509` | X.509 certificate keys | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.PublicKeys` | the publickey subsystem | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.HostKeys.Dns` | host key checks against DNS SSHFP records | `Ssh.Protocol` |
| `Ssh.Signers.CertificateStore` | signing with keys in a certificate store | `Ssh.Abstractions` |
| `Ssh.Signers.Pkcs11` | signing with keys in a PKCS#11 module | `Ssh.Abstractions` |
| `Ssh.Algorithms.Legacy` | legacy algorithms, off by default | `Ssh.Protocol` |
| `Ssh.Algorithms.BouncyCastle` | finite-field DH, curve25519 and Ed25519, off by default | `Ssh.Protocol` |
| `Ssh.Profiles.Cnsa` | the CNSA compliance profile | `Ssh.Protocol` |
| `Ssh.Audit` | audit events | `Ssh.Protocol` |
| `Ssh.Audit.Syslog` | audit export to syslog | `Ssh.Audit` |
| `Ssh.Recording` | [terminal session recording](recording-format.md) | `Ssh.Protocol` |
| `Ssh.Server.Policy` | server access policies | `Ssh.Protocol`, `Ssh.Server.Abstractions`, `Ssh.Server` |
| `Ssh.Server.Admin` | live server administration | `Ssh.Protocol`, `Ssh.Server.Abstractions`, `Ssh.Server` |
| `Ssh.Server.Terminal` | shell and command handlers for the server | `Ssh.Protocol`, `Ssh.Server.Abstractions`, `Ssh.Server` |
| `Ssh.Broker` | sharing one connection between processes | `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Resume` | [keeping a session across a network loss](resume.md), the client half | `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Resume.Server` | the server half of session resume | `Ssh.Protocol`, `Ssh.Server.Abstractions`, `Ssh.Resume` |
| `Ssh.Automation` | prompt-and-response automation | `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Certificates` | draft certificates, experimental | `Ssh.Protocol`, `Ssh.Server.Abstractions` |
| `Ssh.Signatures` | draft signature files, experimental | `Ssh.Protocol` |
| `Ssh.Testing` | in-memory transport and fake peers for consumers | `Ssh.Client`, `Ssh.Server` |
| `Ssh.HostKeys.Rotation` | draft host key rotation, experimental | `Ssh.Protocol` |
| `Ssh.Authentication.Kem` | draft KEM authentication, experimental, the client half | `Ssh.Protocol`, `Ssh.Client.Abstractions` |
| `Ssh.Authentication.Kem.Server` | the server half of KEM authentication | `Ssh.Protocol`, `Ssh.Server`, `Ssh.Authentication.Kem` |
| `Ssh.Algorithms.Experimental` | draft algorithms, experimental | `Ssh.Protocol` |
| `Ssh.Extensions.Experimental` | draft protocol extensions, experimental | `Ssh.Protocol` |
| `Ssh.Extensions.Experimental.KeyFormat` | the RFC 4716 revision, experimental | `Ssh.Protocol` |

`test/ssh/` holds test projects for most projects above, and the shared test library `Ssh.TestKit`; most
`.Abstractions` projects have none. It also holds interoperability, fuzz and native AOT smoke tests. `Ssh.Protocol` also references the `Microsoft.Extensions` dependency injection and options
abstractions, for the builders. The dependency rules are in [Architecture](../architecture.md#the-ssh-product).

## Layers

`Ssh.Protocol` holds the transport, the message codecs and the connection protocol. User authentication is run by
`Ssh.Client` and `Ssh.Server` over the transport; each then starts the connection with the authenticated user.

`Ssh.Server` can run each connection's protocol in [a network process](separation.md). An application cannot set that
mode itself; a server with `Ssh.Server.Accounts` is always separated
([usage](../../guide/ssh/accounts.md)).

## Scope

Covered: the SSH-2 transport, user authentication and connection protocols, key files and host key verification, the
agent protocol, TCP and X11 forwarding, SFTP, and audit and operations features. Features built from an Internet-Draft are
marked experimental ([diagnostic ids](../experimental-ids.md)). The targets are linux-x64 and win-x64, with native AOT.

Not in scope:

- SSH-1, including the compatibility identification.
- SCP, and UDP, Unix-socket and tun forwarding: no RFC or IETF draft specifies them. A consumer can add a
  forwarding protocol of their own.
- Operating systems other than Linux and Windows, and processors other than x64.
- Replacing the SSH code Workflow and DTFx use. Those products do not reference this one. Under `src/nettiller`, only
  `NetTiller.Protocol.Ssh` may, and only `Ssh.Client`.

## Algorithms

The libraries use only the algorithms the .NET 10 class library provides (`System.Security.Cryptography`), and write
no cryptographic primitive of their own. AES counter mode is built on the .NET AES block cipher. The one exception is
`Ssh.Algorithms.BouncyCastle`, in `src/ssh/Algorithms/BouncyCastle/`, which takes its primitives from
`BouncyCastle.Cryptography`. No other project under `src/ssh/` takes that library, and no project under
`src/nettiller` may reference that project.

These are not built in:

- curve25519 key exchange and Ed25519 signatures: in `Ssh.Algorithms.BouncyCastle`.
- Finite-field Diffie-Hellman, fixed groups and group exchange: in `Ssh.Algorithms.BouncyCastle`. Without that package a
  peer that offers only finite-field Diffie-Hellman cannot connect, although RFC 9142 makes
  `diffie-hellman-group14-sha256` mandatory. The SHA-1 methods need a verb of their own; group exchange takes 2048 to
  8192 bits and does not answer the old request of RFC 4419 section 5.
- curve448 and Ed448, sntrup761, ChaCha20-Poly1305 in its SSH form, and the Scloud+ method: in no package.

A consumer can plug any of these in, or an algorithm of their own, through the public contracts. The full table of
algorithms and their status is in [the algorithm requirements](spec/algorithms.md).

## Extension model

The libraries are extended the way NetTiller is extended. A package adds a feature with a verb, an extension
method on the client or server builder or on one of its scopes (algorithms, authentication, governance, observability,
transport, channels and forwarding):

| Verb | Effect |
|---|---|
| `Use` | selects the one implementation of an exclusive seam, such as a signer, host key verifier or carrier |
| `Add` | registers one more item, such as a cipher, authentication method, audit sink or subsystem |
| `Remove` | takes an item out, built-ins included |
| `Update` | changes an item in place |

A verb registers public contracts in the container and records itself in a feature log, and a mistake stops the host at
start. Built-ins and first-party packages use only the public contracts, registries are per instance, and there is no
plugin type, manifest or assembly scanning, so trimming and native AOT keep working. The contracts carry bytes, so an
implementation needs no .NET key type.

What runs around a connection or a request is [middleware](middleware.md): both sides have a pipeline with fixed built-in
checks and a place for those of a package or an application.

A client and a server of one name share that registry, except for what serves or takes part in a connection as one side
of it: handlers, subsystems, forwarding items and protocol extensions belong to the side they were added on. A package
that adds a name again changes nothing when the item is equal to the first, and stops the host when it differs. Two
factories are told apart by their method, not by what they capture.

`AddSsh` gives each client or server name a registry of its own and adds the built-ins with these verbs, strongest
first:

| Kind | Built in |
|---|---|
| Key exchange methods | the ML-KEM hybrids, where the platform has ML-KEM; ECDH with nistp521, nistp384 and nistp256 |
| Public key algorithms | ECDSA with nistp521, nistp384 and nistp256; `rsa-sha2-512`, `rsa-sha2-256` |
| Ciphers | `AEAD_AES_256_GCM`, `aes256-gcm@openssh.com`, `AEAD_AES_128_GCM`, `aes128-gcm@openssh.com`, where the platform has AES-GCM; `aes256-ctr`, `aes192-ctr`, `aes128-ctr` |
| MACs | `hmac-sha2-512`, `hmac-sha2-256` |
| Compression | `none` |
| Key types | the ECDSA and RSA key types |

Legacy and experimental algorithms are never built in. The two `@openssh.com` names of AES-GCM come from an expired
draft and are built in all the same.

The start-up check reports every mistake at once, among them a name that two packages add, a name that SSH cannot carry,
a category whose algorithms were all removed, and a cipher or key exchange method that declares too little.

## Specification only

Design and code come from specifications. No information from any SSH implementation in any language is used: not its
source, documentation, issues, blog posts, Q&A or observed behaviour. This includes the SSH code in this repository that
is built on a third-party library, and decompiled binaries. No cryptography implementation's source is read either.

For calling the operating system, and for nothing else, the manual pages of the operating system (Linux man-pages) and
its interface headers are allowed sources. A file that holds a value of that interface names the page or the header.
The manual pages of PAM and of the `passwd` command count among them, for operating system accounts: they are used for
calling the operating system and for nothing else.

One exception, for test code only: a test project that runs another implementation's programs as a peer may read their
manual pages for the options and configuration it needs to run them. Nothing learned there is used in code under `src/`.

A second exception, for the project owner's decisions on defaults: what a peer's published manual pages and release notes
say it does by default may be compared with what these libraries do. No source code is read and no text is copied; the
behaviour that results is designed and tested from the specifications.

A third exception, for one file format: the line format of the `authorized_keys` text file, which no specification defines,
is taken from the published `sshd` manual page, so that users' existing key files can be read. The code that reads it
names the page.

A fourth exception, for one more file format, by the project owner's decision: the entry of the X authority file, which no
document defines, is taken from the source of the X.Org library libXau, release 1.0.12 from x.org, so that a Windows
server can write the file without `xauth`. Read were `AuWrite.c` (the layout), `AuGetBest.c` (what an entry matches),
`AuFileName.c` (which file is read), `include/X11/Xauth.h` (the family values) and `COPYING`. It covers this format and
nothing else, is not an SSH implementation, and no code of it is copied; the code that writes it names the library.

Allowed sources:

- rfc-editor.org, datatracker.ietf.org, iana.org, trustee.ietf.org
- nist.gov, csrc.nist.gov, pages.nist.gov, w3.org, opentelemetry.io
- the NTRU Prime specification, the PROXY protocol specification, the OASIS PKCS#11 specification, ECMA-48
- Microsoft Learn and the .NET reference pack XML
- Linux man-pages and operating-system interface headers, for calls to the operating system only
- for the byte layout of the X11 connection setup and nothing else, the X.Org
  [X Window System Protocol](https://www.x.org/releases/current/doc/xproto/x11protocol.html)
- for the entry of the X authority file and nothing else, the source of X.Org libXau named above

Two kinds of data from elsewhere are allowed, in test projects only:

- The vector JSON files of the NIST ACVP-Server and Wycheproof repositories, with their licences. No code from either
  repository is opened, and each set records the commit and licence it came from.
- An OpenSSH container for interoperability tests. What a test observes does not change `src/` without an argument from a
  specification.

When a specification is silent or ambiguous, the gap is recorded with the readings, the chosen one and the reason, in the
digest and beside the code that depends on it. It is not settled by looking at an implementation. Prefer deriving a value
from its formula to copying it. Code, constants or vectors copied from an RFC keep the notice of that RFC's licence.

### What cannot be certified

Nobody can certify this as a clean room. Every AI model used on the work was trained on public code that very likely
includes SSH and cryptography implementations. The source rules, the recorded digest, the citations, a provenance review
and the architecture tests lower the risk and leave evidence. Closing the rest takes counsel and human reviewers.

## Specification digest

[`spec/`](spec/) turns the cited sections into numbered requirements, paraphrased and never pasted. Implementers work from
it and, once they exist, from the test-case documents. Each requirement has an id, a strength and a source, and each page
records its spec gaps. The [documentation index](../../README.md#ssh-specification-digest) lists the pages.

To change behaviour, check the digest first. If it is wrong or silent, read the specification, correct the digest or
record the gap, and then change the code.

Each C# source file under `src/ssh/` names what it implements in the XML `<remarks>` of its type:

```csharp
/// <remarks>
/// Specification: RFC 4253 section 7.1; draft-ietf-sshm-strict-kex-03 section 2.
/// </remarks>
```

RFCs and drafts are named with their section (drafts with the revision) and need no link. Other documents need a link.
Our own designs and plain plumbing say `Specification: none (GoldBull design)`.

## Test cases

Behaviour is built in three steps: test-case documents, then the public API with failing tests, then the implementation.
The case documents are in `test-cases/`, listed in the [docs index](../../README.md#ssh-test-cases). A test written
before its code carries `Category=Pending`, which [CI](../ci.md#test-groups) filters out. The interoperability and fuzz
tests, and those of `Ssh.Algorithms.BouncyCastle`, have no case documents; each class says in its comments what it
proves.

## Architecture checks

The tests in `test/architecture` enforce these rules.

| Test class | Rule |
|---|---|
| `SshProductRuleTests` | product boundary, `.Abstractions` with no package and no code reference, no SSH library, no third-party cryptography library outside the BouncyCastle project |
| `SshCitationRuleTests` | every C# file under `src/ssh/` names its specification |
| `SshNameRuleTests` | every algorithm name literal is registered at IANA or allow-listed with its document |
| `SshExperimentalRuleTests` | experimental marks use a `GBSSH` id that has a row in the registry |
| `SshSourceRuleTests` | no mutable static state, no `InternalsVisibleTo` between production projects |
| `SshProvenanceRuleTests` | no other implementation's name and no foreign copyright notice in the SSH projects |
| `SshTestCaseRuleTests` | case documents are well formed and tests and cases match |
| `CiTestSelectionTests` | every SSH test step excludes pending cases |

The IANA names come from a committed snapshot, `test/architecture/Data/ssh-iana-parameters.txt`, whose header records its
source and retrieval date. The name and provenance checks catch only what their patterns recognise. A clean result is no
evidence that nothing was copied.

```bash
dotnet test --project test/architecture/Architecture.Tests.csproj --filter-class "*.Ssh*"
```
