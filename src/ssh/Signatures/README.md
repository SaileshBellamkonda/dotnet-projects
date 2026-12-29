# GoldBull.Ssh.Signatures

Draft signature files made and verified with SSH keys.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH006`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Signatures
```

## Use

`SshSignatureFile.SignAsync` and `VerifyAsync` make and check detached signatures. A verifier names the namespace, the
trusted keys and the algorithms it accepts.

## Documentation

[SSH guide: signature files](https://saileshbellamkonda.github.io/dotnet-projects/ssh/signature-files.html)
