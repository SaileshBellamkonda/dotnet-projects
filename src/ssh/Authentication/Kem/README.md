# GoldBull.Ssh.Authentication.Kem

Draft KEM authentication for SSH, the client half.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH008`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Authentication.Kem
```

## Use

`SshKemAuthenticationMethod` logs a user in with a KEM key. The server needs `GoldBull.Ssh.Authentication.Kem.Server`.

## Documentation

[SSH guide: KEM authentication](https://saileshbellamkonda.github.io/dotnet-projects/ssh/kem-authentication.html)
