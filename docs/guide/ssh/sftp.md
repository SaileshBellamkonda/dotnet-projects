# SFTP over SSH

SFTP support for the GoldBull SSH libraries is under development. Only the project for its contracts,
`Ssh.Sftp.Abstractions`, exists. It has no types yet and no package is published.

## Experimental status

SFTP is specified by Internet-Drafts only, so the whole `Ssh.Sftp.Abstractions` assembly is marked experimental with the
diagnostic id `GBSSH001`. Code that uses one of its types gets that id as a compile error. To accept that the API can
still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
// Code that uses the SFTP types.
#pragma warning restore GBSSH001
```
