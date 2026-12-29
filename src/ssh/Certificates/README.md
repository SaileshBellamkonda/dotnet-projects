# GoldBull.Ssh.Certificates

SSH certificates from an Internet-Draft: parsing, signing and verification.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH005`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Certificates
```

## Use

`AddCertificates` turns them on for a client or a server. A verifier decides whether a certificate is trusted.

## Documentation

[SSH guide: certificates](https://saileshbellamkonda.github.io/dotnet-projects/ssh/certificates.html)
