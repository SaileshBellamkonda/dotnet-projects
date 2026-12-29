# Strict key exchange over SSH

Strict key exchange stops an attacker on the network from adding or removing messages while the keys are agreed. It is
on by default and takes effect when both sides offer it. The protocol library, `Ssh.Protocol`, is under development and
no package is published.

## Experimental status

Strict key exchange is specified by an Internet-Draft only, so the members that control or report it are marked
experimental with the diagnostic id `GBSSH002`. Code that uses one of them gets that id as a compile error. To accept
that the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH002 // Strict key exchange is experimental.
options.StrictKeyExchange = false;
#pragma warning restore GBSSH002
```
