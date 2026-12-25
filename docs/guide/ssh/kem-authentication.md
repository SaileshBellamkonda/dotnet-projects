# KEM authentication for SSH

With the `publickey-kem` method a user logs in with an ML-KEM key instead of a signature key: the server encapsulates to
the public key, and the client shows that it holds the private key by opening the result
(draft-liu-sshm-kem-userauth-00). `Ssh.Authentication.Kem` holds the client half and what both sides share.
`Ssh.Authentication.Kem.Server` holds the server half, so that a client application does not reference the server
library. Neither package is published yet.

## Experimental status

The feature is specified by Internet-Drafts only, so both assemblies are marked experimental with the diagnostic id
`GBSSH008`, and the names on the wire are provisional. Code that uses one of their types gets that id as a compile error.
To accept that the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH008 // KEM authentication is experimental.
server.AddKemAuthentication("app");
#pragma warning restore GBSSH008
```

## Server

`AddKemAuthentication` adds the method to a server; referencing the package adds nothing on its own. The server asks the
public key verifier it uses for `publickey` whether a key may log the user in, so the same authorized keys decide both
methods. It asks before it encapsulates, and again when the answer arrives. The restrictions of a key, such as a forced
command or a list of source addresses, apply as they do for `publickey`. A server with neither a verifier nor an
authorized keys store accepts no key.

A public key blob is `string` key format name, then `string` encapsulation key. The server accepts it only when the
format belongs to the algorithm, the key has the length of its parameter set and it passes the modulus check of FIPS 203.

| Algorithm | Key format | Key bytes | Ciphertext bytes |
|-----------|------------|-----------|------------------|
| `ssh-mlkem-768-hmac-sha256` | `ssh-mlkem-768` | 1184 | 1088 |
| `ssh-mlkem-1024-hmac-sha256` | `ssh-mlkem-1024` | 1568 | 1568 |
| `ssh-mlkem-512-hmac-sha256` | `ssh-mlkem-512` | 800 | 768 |

| Option of `SshKemAuthenticationOptions` | Default | Meaning |
|------------------------------------------|---------|---------|
| `MaximumAttempts` | 6 | Encapsulations one connection gets, 1 to 100. A request that needs one more ends the connection. |
| `ChallengeTimeout` | 60 seconds | How long a challenge waits for its answer, at most an hour. |

The limits of the server on authentication attempts apply beside these. A setting out of range fails the start.

The server encapsulates with the class library's ML-KEM. To use another implementation, register an `ISshKemProvider`
service, keyed by the name of a named server to use it for that server only. Where the provider cannot encapsulate, the
method is not offered and the start writes a warning (event 17150).

The signature algorithm list the server sends (`server-sig-algs`) does not name these algorithms, and the CNSA profile
allows neither the method nor its keys.

## Client

A client needs no verb. It puts the method, with its keys, into the credentials of a connection:

```csharp
#pragma warning disable GBSSH008 // KEM authentication is experimental.
using SshKemPrivateKey key = new(MLKem.ImportFromPem(pem));
SshCredentialSet credentials = new() { Methods = [new SshKemAuthenticationMethod(key)] };
#pragma warning restore GBSSH008
```

`key.PublicKey` is what the server has to know. A key that is not in memory, such as one in a hardware module, implements
`ISshKemPrivateKey`.

The client answers a challenge only when it repeats the algorithm and the key of the request and its ciphertext has the
right length, and only on a transport that has authenticated the server. To make sure that no other method is used when
this one fails, name only `publickey-kem` in the allowed methods of the client.
