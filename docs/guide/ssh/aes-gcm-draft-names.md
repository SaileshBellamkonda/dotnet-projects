# AES-GCM draft names over SSH

AES-GCM is offered by default under four names, ahead of AES counter mode: `AEAD_AES_256_GCM`,
`aes256-gcm@openssh.com`, `AEAD_AES_128_GCM` and `aes128-gcm@openssh.com`, in this order. The `AEAD` names are those of
RFC 5647. Many implementations know the same ciphers only with the suffix `@openssh.com`, or as `aes128-gcm` and
`aes256-gcm`. The last two are not offered unless they are registered. The protocol library, `Ssh.Protocol`, is under
development and no package is published.

## The names with the suffix

Only an expired Internet-Draft names `aes128-gcm@openssh.com` and `aes256-gcm@openssh.com`. They are offered by default
and are not marked experimental, because so many peers need them. To leave one out, remove it:

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms
    .RemoveCipher("Contoso.Gateway", SshCipherNames.AES128_GCM_PRIVATE_NAME));
```

## Experimental status

`aes128-gcm` and `aes256-gcm` are specified by the same draft only, so `Aes128` and `Aes256` of `SshAesGcmCipher` are
marked experimental with the diagnostic id `GBSSH004`. Code that uses one of them gets that id as a compile error. To
accept that the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.
ISshCipherAlgorithm cipher = SshAesGcmCipher.Aes256;
#pragma warning restore GBSSH004
```
