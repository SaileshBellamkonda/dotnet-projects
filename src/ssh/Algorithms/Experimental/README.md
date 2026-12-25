# GoldBull.Ssh.Algorithms.Experimental

Draft SSH algorithms: post-quantum signatures and key exchange.

🧪 Experimental: specified by Internet-Drafts only, so the whole assembly is marked with the diagnostic id `GBSSH009`.
Using one of its types is a compile error until you suppress that id, in the smallest scope that needs it.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Algorithms.Experimental
```

## Use

`AddMlDsa`, `AddCompositeSignatures` and `AddPureMlKem` add them, and `UseCnsa2Profile` (`GBSSH012`) applies the CNSA
2.0 profile.

## Documentation

[SSH guide: draft algorithms](https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-algorithms.html)
