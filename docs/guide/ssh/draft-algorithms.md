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

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Algorithms.Experimental` assembly is marked experimental
with the diagnostic id `GBSSH009`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH009 // Draft algorithms is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH009
```
