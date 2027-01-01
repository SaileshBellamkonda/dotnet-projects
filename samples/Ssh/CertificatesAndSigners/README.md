# SSH certificates and signers sample

A user authority and a host authority certify a user key and a host key. The server trusts the first for user logins,
the client the second for the host key, so neither side lists the other's keys. A certificate that has expired is
refused.

`VaultSigner` is an `ISshSigner` of an application's own: it signs for the user and for the authorities and never hands
out a private key. See [signers](../../../docs/guide/ssh/signers.md) and
[certificates](../../../docs/guide/ssh/certificates.md).

The libraries read and judge certificates but issue none, so `CertificateIssuer` writes the fields of the certificate
format itself. Certificates are experimental (`GBSSH005`).

```bash
dotnet run --project samples/Ssh/CertificatesAndSigners
```

The program ends by itself and exits with 0 when everything held.
