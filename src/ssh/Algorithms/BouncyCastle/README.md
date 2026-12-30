# GoldBull.Ssh.Algorithms.BouncyCastle

SSH finite-field Diffie-Hellman, curve25519 and Ed25519 on the primitives of BouncyCastle. Referencing the package adds
nothing on its own.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Algorithms.BouncyCastle
```

## Use

`AddBouncyCastleAlgorithms` adds `curve25519-sha256` (also as `curve25519-sha256@libssh.org`), the Diffie-Hellman
methods with SHA-2 (`diffie-hellman-group14-sha256`, `group16-sha512`, `group18-sha512`,
`diffie-hellman-group-exchange-sha256`) and `ssh-ed25519`.

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddBouncyCastleAlgorithms("MyApplication"));
```

`AddBouncyCastleSha1KeyExchanges` adds `diffie-hellman-group14-sha1`, `diffie-hellman-group-exchange-sha1` and
`diffie-hellman-group1-sha1`. They are weak: use them only to reach a peer that offers nothing better.

Ed25519 private keys are read from PKCS#8 files, encrypted or not. Other private key file formats are not read.

The primitives come from `BouncyCastle.Cryptography` (MIT licence). None of its SSH code is used; the SSH formats are
written from their specifications. The primitives are not reviewed by this project.

## Documentation

[SSH guide: overview](https://saileshbellamkonda.github.io/dotnet-projects/ssh/index.html)
