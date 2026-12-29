# Certificates for SSH

`Ssh.Certificates` holds certificate formats other than X.509. The package is not published yet. `AddCertificates` turns
them on for a client or a server:

```csharp
#pragma warning disable GBSSH005 // Certificates is experimental.
server.ConfigureAlgorithms(algorithms => algorithms.AddCertificates("my-app"));
#pragma warning restore GBSSH005
```

It adds the RSA with SHA-2 and ECDSA certificate algorithms. `AddWeakCertificateAlgorithms` adds those that sign with
SHA-1 or DSA. `SshCertificate.Parse` checks the form only; a verifier decides whether a certificate is trusted.

A user certificate with an end of validity gives a time-limited login, which is refused the public key subsystem: a key
added there would outlive the certificate. The same holds for X.509 certificates, except one with no end (a date in the
year 9999).

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Certificates` assembly is marked experimental
with the diagnostic id `GBSSH005`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH005 // Certificates is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH005
```
