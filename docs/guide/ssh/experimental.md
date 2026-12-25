# Experimental SSH features

🧪 A feature specified only by an Internet-Draft is marked experimental. Using it is a compile error with its diagnostic
id, until you suppress that id in the smallest scope that needs it.

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
// Code that uses the SFTP types.
#pragma warning restore GBSSH001
```

| Id | Feature | Page |
|---|---|---|
| `GBSSH001` | SFTP | [SFTP over SSH](sftp.md) |
| `GBSSH002` | Strict key exchange | [Strict key exchange](strict-key-exchange.md) |
| `GBSSH003` | Delayed compression | [Delayed compression](delayed-compression.md) |
| `GBSSH004` | AES-GCM draft names | [AES-GCM draft names](aes-gcm-draft-names.md) |
| `GBSSH005` | Certificates | [Certificates](certificates.md) |
| `GBSSH006` | Signature files | [Signature files](signature-files.md) |
| `GBSSH007` | Host key rotation | [Host key rotation](host-key-rotation.md) |
| `GBSSH008` | KEM authentication | [KEM authentication](kem-authentication.md) |
| `GBSSH009` | Draft algorithms | [Draft algorithms](draft-algorithms.md) |
| `GBSSH010` | Draft extensions | [Draft extensions](draft-extensions.md) |
| `GBSSH011` | RFC 4716 revision | [Draft extensions](draft-extensions.md) |
| `GBSSH012` | CNSA 2.0 profile | [Draft algorithms](draft-algorithms.md) |

Features that an RFC specifies, the legacy algorithms and our own designs are not marked. Legacy algorithms
(`Ssh.Algorithms.Legacy`) are never built in; `AddLegacyAlgorithms` adds them.
