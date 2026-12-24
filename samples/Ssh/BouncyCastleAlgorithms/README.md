# SSH algorithms from BouncyCastle

The SSH libraries ship only algorithms that .NET provides. This sample plugs others in through the public contracts,
with the primitives of `BouncyCastle.Cryptography` (MIT licence). It uses none of the SSH helpers of that package; the
SSH formats are written from their specifications.

**This is a sample, not reviewed cryptography.** Review it yourself before you rely on it.

The SSH libraries are still under development, so the sample compiles but cannot be used yet: their builders and verbs
throw `NotImplementedException`.

| Verb | Adds | Specification |
|---|---|---|
| `AddCurve25519KeyExchange` | `curve25519-sha256` | RFC 8731, RFC 5656 section 4, RFC 7748 |
| `AddGroup14KeyExchange` | `diffie-hellman-group14-sha256` | RFC 8268, RFC 4253 section 8, RFC 3526 |
| `AddEd25519` | the `ssh-ed25519` key type and signature algorithm | RFC 8709, RFC 8032 |
| `AddChaCha20Poly1305` | `chacha20-poly1305` and `chacha20-poly1305@openssh.com` | draft-ietf-sshm-chacha20-poly1305-04 |

`AddBouncyCastleAlgorithms` calls all four:

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddBouncyCastleAlgorithms());
```
