# SSH keys and identity

## Key files

`SshPrivateKeyFile` reads and writes private keys in the PKCS#8 text form; an encrypted file uses PBES2 with AES-256-CBC
and PBKDF2. No other private key format is read. `WriteFileAsync` makes the file readable by its owner only.

`SshKnownHostsFile` and `SshAuthorizedKeysFile` are stores in a format of our own, not another tool's; the contributor
documentation (`docs/dev/ssh/key-formats.md`) describes it. Both read the file on each call, so a change by another
process is seen. `ISshKnownHostStore` and `ISshAuthorizedKeyStore` let you keep them elsewhere.

## Host key trust

A client judges a host key with an `ISshHostKeyVerifier`. When none is selected it uses the registered
`ISshKnownHostStore`, and with no store it refuses every key.

```csharp
client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
    "my-app",
    new SshKnownHostsFile("/var/lib/my-app/known_hosts")));
```

- An unknown key is refused unless an `ISshUnknownHostKeyPolicy` accepts it, and the policy is never asked about a
  changed, revoked or rejected key. The libraries do not store an accepted key; the policy does that if it wants.
- `SshHostTrust` on a `SshConnectionIdentity` judges one connection by another verifier, and
  `SshConnectionIdentity.ExpectedHostKey` accepts exactly one key.
- [Host key rotation](host-key-rotation.md) and [certificates](certificates.md) are draft features, and
  `SshSshfpHostKeyVerifier` (`Ssh.HostKeys.Dns`) checks keys against DNS `SSHFP` records.
- X.509 keys are in `Ssh.Certificates.X509`.

## Signers

A signer (`ISshSigner`) signs with a key that can stay where it is: a certificate store or a PKCS#11 module, or one of
your own. See [signers](signers.md).

## The agent

`Ssh.Agent` holds the agent protocol: a client of an agent (`SshAgentClient`) and agent forwarding. An agent is
reached with `SshUnixAgentConnector` over a Unix socket, which on Linux has to be served by this user or root, or with
`SshNamedPipeAgentConnector` over a Windows named pipe. The server's separated mode has run on Windows in CI only, and
[operating system accounts](accounts.md#windows) turn it on.

## GSS-API and the publickey subsystem

`Ssh.Authentication.Gssapi` adds GSS-API authentication and key exchange. `Ssh.PublicKeys` adds the publickey subsystem,
which lets a user manage their authorized keys over a connection; `SshPublicKeyClient` is its client. Additions and removals, and those refused, are
[audited](audit.md#changes-of-authorized-keys).
