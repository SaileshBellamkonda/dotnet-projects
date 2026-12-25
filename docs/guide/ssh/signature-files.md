# Signature files for SSH

`Ssh.Signatures` signs data with an SSH key into a detached, armored signature file and verifies such files. The
package is not published yet.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.Signatures` assembly is marked experimental
with the diagnostic id `GBSSH006`. Code that uses one of its types gets that id as a compile error. To accept that
the API can still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH006 // Signature files is experimental.
// Code that uses the types of this assembly.
#pragma warning restore GBSSH006
```

## Signing

```csharp
await using FileStream data = File.OpenRead("release.tar");
string signature = await SshSignatureFile.SignAsync(data, signer, "file@example.com");
```

`signer` is any `ISshSigner`: a key read from a file, an agent identity or a token ([signers](signers.md)). The data is
read as a stream and hashed with SHA-512 unless you pass SHA-256. A certificate signer makes no signature file.

The namespace says what the signature is for. Choose one per purpose, so that a signature made for one is refused for
another.

## Verifying

```csharp
await using FileStream data = File.OpenRead("release.tar");
SshSignatureFileVerificationOptions options = new()
{
	Namespace = "file@example.com",
	TrustedKeys = [releaseKey],
	Algorithms = ["ecdsa-sha2-nistp256", "rsa-sha2-512"],
};
SshSignatureFileInfo info = await SshSignatureFile.VerifyAsync(data, signature, options);
```

A file that is not accepted raises `SshSignatureFileException`, whose `Failure` says why. Nothing is returned for a file
that is only partly right.

- `TrustedKeys` says whose signature you want. List the keys of the expected signer only. The key inside the file is
  never trusted on its own; `info.PublicKey` is the key of your list that verified.
- `ssh-rsa` and `x509v3-ssh-rsa` hash with SHA-1 and are never accepted.
- ECDSA and RSA with SHA-2 verify without further setup. For another algorithm, pass the `ISshRegistry` that holds it
  as `Registry` and list its name.
- The signature file may use LF or CR LF line ends and is at most 256 KiB. The data is verified byte for byte, so a
  change of its line ends fails.
