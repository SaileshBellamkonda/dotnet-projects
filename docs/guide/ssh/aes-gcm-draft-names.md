# AES-GCM draft names over SSH

AES-GCM is offered under the registered names `AEAD_AES_128_GCM` and `AEAD_AES_256_GCM`. Many implementations know the
same ciphers only as `aes128-gcm` and `aes256-gcm`, or with the suffix `@openssh.com`. Those names are not offered unless
they are registered. The protocol library, `Ssh.Protocol`, is under development and no package is published.

## Experimental status

The draft names are specified by an Internet-Draft only, so `Aes128`, `Aes256`, `Aes128PrivateName` and
`Aes256PrivateName` of `SshAesGcmCipher` are marked experimental with the diagnostic id `GBSSH004`. Code that uses one of
them gets that id as a compile error. To accept that the API can still change, suppress that id only, in the smallest
scope that needs it:

```csharp
#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.
ISshCipherAlgorithm cipher = SshAesGcmCipher.Aes256PrivateName;
#pragma warning restore GBSSH004
```
