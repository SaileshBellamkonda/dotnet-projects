# Draft algorithms for SSH

`Ssh.Algorithms.Experimental` holds algorithms that only drafts specify. No package is published yet. Referencing the
project adds nothing: each group of algorithms has its own call.

## ML-DSA and composite keys

| Call | Names | Draft |
|---|---|---|
| `AddMlDsa` | `ssh-mldsa-44`, `ssh-mldsa-65`, `ssh-mldsa-87` | draft-sfluhrer-ssh-mldsa-08 |
| `AddCompositeSignatures` | `ssh-mldsa87-p384` | draft-ietf-sshm-composite-sigs-01 |

```csharp
#pragma warning disable GBSSH009 // Draft algorithms are experimental.
services.AddSshClient().ConfigureAlgorithms(algorithms => algorithms
    .AddMlDsa("MyApplication")
    .AddCompositeSignatures("MyApplication"));
#pragma warning restore GBSSH009
```

The names are added after the ones already there, so they are not preferred unless you change the order. `SshMlDsaPrivateKey`
takes an ML-DSA key of .NET, and `SshCompositePrivateKey.Generate` makes a composite key. Both work as host keys and as
user keys, and both are written to and read from key files.

- Both need `MLDsa.IsSupported`. Where the platform has no ML-DSA the names are not offered, and the start logs that
  (event 17100).
- A composite signature is accepted only when the ML-DSA signature and the ECDSA signature are both right.
- To turn ML-DSA off, register an `ISshPostQuantumPlatform` as an instance before the calls above. One registered later,
  or through a factory, is asked at start, and the start fails when it refuses what was added.
- The drafts give no private key format for ML-DSA. An agent is given the public key and the 32 byte seed, so a key
  without its seed cannot be added to an agent.
- A composite key file holds the PKCS#8 form of the LAMPS composite draft.
- `ssh-mldsa87-p384-cert` certificates are not read yet.

## ML-KEM alone

`AddPureMlKem` adds `mlkem1024-sha384`, `mlkem768-sha256` and `mlkem512-sha256` (draft-harrison-sshm-mlkem-04). The
libraries already offer the hybrids of ML-KEM with elliptic curve Diffie-Hellman where the platform has ML-KEM; these
methods have no classical part.

```csharp
#pragma warning disable GBSSH009 // Draft algorithms are experimental.
services.AddSshClient().ConfigureAlgorithms(algorithms => algorithms.AddPureMlKem("MyApplication"));
#pragma warning restore GBSSH009
```

- The names are added after the ones already there, so a hybrid is chosen when both sides have one.
- They need `MLKem.IsSupported`. Where the platform has no ML-KEM they are not offered, and the start logs that (event
  17100). `ISshPostQuantumPlatform` turns them off as it does ML-DSA, and an exchange asks it again each time.

## CNSA 2.0 profile

`UseCnsa2Profile` restricts a client or a server to the profile of draft-becker-cnsa2-ssh-profile-08. It is an
Internet-Draft of one author without consensus, and it is not the profile of RFC 9212. The call adds the algorithms the
profile needs, so the calls above are not wanted with it. The profile has a diagnostic id of its own, `GBSSH012`:

```csharp
#pragma warning disable GBSSH012 // The CNSA 2.0 profile is experimental.
services.AddSshServer().UseCnsa2Profile("MyApplication");
#pragma warning restore GBSSH012
```

| Kind | What stays |
|---|---|
| Key exchange | `mlkem1024-sha384` |
| Host and user keys | `ssh-mldsa-87` |
| Cipher | `AEAD_AES_256_GCM` (also its own MAC) and `aes256-gcm@openssh.com` |
| Compression | `none` |
| Authentication | `publickey` and `password` |

- The profile filters after registration, whatever the order of the calls. What the libraries register and the profile
  does not allow is left out. What an application or another package adds of it stops the start of the host with a
  problem that names it, and the running registry takes nothing in.
- Only the implementations of these libraries are taken: an own algorithm under one of the names is refused.
- A client sends no `none` request, and it refuses an unknown host key whatever its policy for unknown keys says. A
  host key verifier of your own still decides for itself.
- A new key exchange that would change a cipher ends the connection.
- There is no certificate algorithm for `ssh-mldsa-87`, although the draft recommends certificates. With the
  certificate package added, the start fails.
- The start fails where the platform has no ML-DSA or no ML-KEM. An `ISshPostQuantumPlatform` of your own is asked
  too, and it does the ML-DSA verification under the profile as it does without it.
- Order the two cipher names with `UpdateAlgorithmOrder` when one of them has to be preferred.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Algorithms.Experimental` assembly is marked experimental
with the diagnostic id `GBSSH009`. Code that uses one of its types gets that id as a compile error. The CNSA 2.0
profile is the exception: `UseCnsa2Profile` carries `GBSSH012`, and a caller of it gets that id. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH009 // Draft algorithms is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH009
```
