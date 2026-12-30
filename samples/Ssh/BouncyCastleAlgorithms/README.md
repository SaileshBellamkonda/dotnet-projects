# A plugged-in SSH cipher on BouncyCastle

This sample plugs `chacha20-poly1305` in through the public contracts, the way another company would, with the
primitives of `BouncyCastle.Cryptography` (MIT licence). It uses none of the SSH helpers of that package; the SSH
formats are written from their specifications.

Finite-field Diffie-Hellman, curve25519 and Ed25519 are in the package `GoldBull.Ssh.Algorithms.BouncyCastle`
(`src/ssh/Algorithms/BouncyCastle`).

**This is a sample, not reviewed cryptography.** Review it yourself before you rely on it.

The SSH libraries are still under development and no package is published. The interoperability tests
(`test/ssh/Interop`) register this cipher.

| Verb | Adds | Specification |
|---|---|---|
| `AddChaCha20Poly1305` | `chacha20-poly1305` and `chacha20-poly1305@openssh.com` | draft-ietf-sshm-chacha20-poly1305-04 |

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddChaCha20Poly1305());
```
