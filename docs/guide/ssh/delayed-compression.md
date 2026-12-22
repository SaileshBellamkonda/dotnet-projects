# Delayed compression over SSH

Delayed compression is the `zlib@openssh.com` method: the connection is compressed only once the user is authenticated,
so a client that has not logged in never reaches the decompressor. It is not offered unless it is registered. The
protocol library, `Ssh.Protocol`, is under development and no package is published.

## Experimental status

The method is specified by an Internet-Draft only, so `SshZlibCompression.Delayed` is marked experimental with the
diagnostic id `GBSSH003`. Code that uses it gets that id as a compile error. To accept that the API can still change,
suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH003 // Delayed compression is experimental.
ISshCompressionAlgorithm compression = SshZlibCompression.Delayed;
#pragma warning restore GBSSH003
```
