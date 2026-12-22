# KEM authentication for SSH

`Ssh.Authentication.Kem` will hold authentication with a key encapsulation mechanism. The project is empty: it has no types yet and no package is
published.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Authentication.Kem` assembly is marked experimental
with the diagnostic id `GBSSH008`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH008 // KEM authentication is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH008
```
