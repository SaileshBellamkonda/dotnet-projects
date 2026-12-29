# Draft extensions for SSH

`Ssh.Extensions.Experimental` holds protocol extensions that only drafts specify: server algorithm preference and
pre-authentication. Each does nothing until it is turned on. The package is not published yet.

## Experimental status

The features are specified by Internet-Drafts only, so the whole `Ssh.Extensions.Experimental` assembly is marked
experimental with the diagnostic id `GBSSH010`. Code that uses one of its types gets that id as a compile error. To
accept that the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH010 // Draft extensions are experimental.
client.UseServerAlgorithmPreference("app");
server.UsePreAuthentication("app", options => options.Secret = secret);
#pragma warning restore GBSSH010
```

## Server algorithm preference

Without it the order of the client decides which algorithms are chosen. With `UseServerAlgorithmPreference` on both
sides the order of the server decides (draft-bider-ssh-server-algs-00): the client adds `server-algs-c` to its key
exchange names, the server `server-algs-s`, and a key exchange follows the server only when both are there. A side
without the package changes nothing.

Only the order changes. What is chosen is still something both sides list and the library knows, so a preference brings
in no algorithm that was not allowed before. Strict key exchange, the security profile and `server-sig-algs` are the same
with it. Delayed compression follows the order of the first key exchange.

## Pre-authentication

With `UsePreAuthentication` a client proves that it holds a shared secret before the server sends any SSH message
(draft-gutmann-ssh-preauth-06). The server puts a new challenge into the comment of its identification line, `C=` and 11
characters; the client answers in the comment of its own line with `R=` and a response made from the challenge and the
secret. A server closes a connection without an answer, or with a wrong one, and counts it as a failed attempt against
the address, so the address lockout of the server applies. A connection the server refuses for
its own limits is closed without a line.

The secret is at least 16 bytes. Whoever can watch a connection can test guesses of it at leisure, so make it random,
and never use a password or another value that authenticates anyone. A server with a shorter one does not start, and a
client with a shorter one does not connect.

A client with a secret waits for the server's line before it sends its own. To a server that sends no challenge it
connects without answering, because the proof says nothing about the server: it does not replace the host key.

Every client of a server with pre-authentication has to hold the secret. Other SSH software does not.

## RFC 4716 revision

`Ssh.Extensions.Experimental.KeyFormat` reads public key files whose body may be a certificate
(draft-josefsson-ssh-rfc4716-00). It is a package of its own, marked with the id `GBSSH011`. Add the certificate types to
the registry, then use `SshRfc4716RevisionFile` where `SshPublicKeyFile` would be used to read; writing is unchanged.
Reading such a file does not say that the certificate is to be trusted.

## Writing an extension of these kinds

The two features use two hooks of `Ssh.Protocol`, both marked with `GBSSH010`, which an extension of your own can
implement and register with `AddExtension`:

- `ISshAlgorithmPreference` names what this side adds to its key exchange names and says whether the server's order
  decides a key exchange.
- `ISshIdentificationExtension` adds to the comment of the identification line and accepts or refuses the peer's line.
  A refusal, an exception or an answer that does not come within the handshake time closes the connection without an SSH
  message.

A connection takes one of each.

An extension belongs to the side whose builder added it: where one application holds a client and a server of one name,
what the client turns on, its pre-authentication secret among it, does not reach the server, and the other way round.
Turn it on for each side that needs it. Adding one name again with another extension stops the host.
