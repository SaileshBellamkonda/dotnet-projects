# Draft extensions for SSH

`Ssh.Extensions.Experimental` will hold protocol extensions that only drafts specify. The project is empty: it has no types yet and no package is
published.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Extensions.Experimental` assembly is marked experimental
with the diagnostic id `GBSSH010`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH010 // Draft extensions is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH010
```
