# Host key rotation for SSH

`Ssh.HostKeys.Rotation` will hold host key rotation. The project is empty: it has no types yet and no package is
published.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.HostKeys.Rotation` assembly is marked experimental
with the diagnostic id `GBSSH007`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH007 // Host key rotation is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH007
```
