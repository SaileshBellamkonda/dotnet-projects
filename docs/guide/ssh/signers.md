# Signers for SSH

A signer signs with a private key that stays where it is. It is an `ISshSigner`, and the client takes it for public key
authentication.

## Certificate store signer

`Ssh.Signers.CertificateStore` signs with the key of a certificate in the platform's certificate store, selected by its
thumbprint. It is not published as a package yet.

```csharp
using SshCertificateStoreSigner signer = new(thumbprint);

SshPublicKeyAuthenticationMethod method = new(signer);
```

The default store is the current user's personal store; `StoreName` and `StoreLocation` name another.

- The server gets the certificate's key as a plain SSH key (`ssh-rsa` or `ecdsa-sha2-*`), and you authorize it like
  any other key. The certificate's names, dates and issuer are not checked.
- RSA keys sign `rsa-sha2-512` and `rsa-sha2-256`. ECDSA keys on nistp256, nistp384 and nistp521 sign the name of
  their curve. Other keys are refused.
- The private key is never exported.
- One signature is made at a time.
- A failure is an `SshKeyException` that names the thumbprint: `KeyNotFound` for a certificate that is not there or has
  no private key, `Unsupported` for the key type and `DeviceUnavailable` for a store that cannot be opened.

### Windows

- A key can be marked as not exportable, and works that way.
- A key with strong protection, or on a smart card, can show a prompt when it signs. A process without a desktop, such
  as a Windows service or a scheduled task, cannot show one: signing fails or waits. Give such a process a key without
  a prompt.
- Cancelling a connection attempt does not close an open prompt. The next signature waits until it is answered.
- A key in the machine's store can only be used by an account that has permission to read it.

### Linux

- Private keys are in the current user's store only. .NET keeps it in files under the user's home directory, so it
  has nothing to do with a desktop key ring or the system's certificate folders. The machine's personal store cannot be
  opened.
- A certificate gets there when .NET code adds it to the store with a persisted key. A user has no store until the
  first one is added.
- There is no prompt, and no key can be marked as not exportable: whoever can read the user's files can take it.
- A signer holds its key from the start, so it still signs after the certificate is removed from the store. Dispose
  of the signer to stop using the key.

## PKCS#11 signer

`Ssh.Signers.Pkcs11` signs with a key pair on a PKCS#11 token, such as a smart card, a hardware security module or a
software token. It is not published as a package yet.

```csharp
SshPkcs11SignerOptions options = new()
{
    ModulePath = configuration["Ssh:Pkcs11Module"]!,
    TokenLabel = "work",
    KeyLabel = "ssh key",
    PinProvider = pinProvider,
};
using SshPkcs11Signer signer = await SshPkcs11Signer.OpenAsync(options, cancellationToken);
```

- The module is a native library that runs in your process with all its rights. Take `ModulePath` from your own
  configuration, never from data a server or a file sends. It has to be a full path.
- The key pair is found by the label of its public key. The private key has the same identifier (`CKA_ID`), or the
  same label. `TokenLabel` can be left out when the module has one token.
- Opening reads the public key without a PIN. The first signature asks your `ISshPkcs11PinProvider` and logs in.
  Return a new array each time: the signer clears it.
- A PIN the token refused is not sent to it again, because a few wrong tries lock a token.
- After a failed signature, for example when the token was taken out, the next one opens a new session and asks for
  the PIN again. The token must still hold the same key.
- A signer makes one call to the token at a time. Cancelling ends your wait, not a call the module is in.
- Disposing a signer closes its session, which ends the login. The module stays loaded and initialized until the
  process ends: `C_Finalize` is never called, since other signers or components can be using the module.
- A key that asks for the PIN at every signature (`CKA_ALWAYS_AUTHENTICATE`) is not supported.

The specification asks for structures without padding. Modules are usually built that way on Windows only, so the
loader packs them there and aligns them elsewhere. Set `PackedStructures` on the loader for a module built
otherwise; a wrong setting makes calls fail or crash.

A failure is an `SshKeyException` that names the key label and the module path: `DeviceUnavailable` for a module or
token that cannot be had, `KeyNotFound`, `WrongPin`, `Passphrase` when no PIN was given and `DeviceRemoved`.

