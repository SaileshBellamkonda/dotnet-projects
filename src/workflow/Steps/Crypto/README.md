# GoldBull.Workflow.Steps.Crypto

Workflow steps that hash, authenticate, sign and verify data: `Crypto/Hash`, `Crypto/Hmac`, `Crypto/VerifyHmac`,
`Crypto/Sign` and `Crypto/Verify`. Keys are configured by name and read from secret references.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Crypto
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Crypto;

builder.Services.AddConnectionSecrets();
builder.Services.Configure<CryptoStepOptions>(options => options.Keys.Add(
    "partner", new CryptoKeyOptions { Secret = "secret:env:PARTNER_KEY", Usage = CryptoKeyUsage.Mac }));
builder.Services.AddWorkflowWorker(worker => worker.AddCryptoSteps());
```

`AddConnectionSecrets` comes from `GoldBull.Connections`. The host fails at start without it, or when a key holds a
value instead of a `secret:` reference.

## Steps

| Step | Key usage | What it does |
|------|-----------|--------------|
| `Crypto/Hash` | none | SHA-256, SHA-384 or SHA-512 digest |
| `Crypto/Hmac` | `Mac` | HMAC with one of the three hashes |
| `Crypto/VerifyHmac` | `Mac` | Checks an HMAC in fixed time |
| `Crypto/Sign` | `Sign` | `RS256`, `PS256`, `ES256` or `ES384` signature |
| `Crypto/Verify` | `Verify` | Checks a signature |

Data is text, taken as its UTF-8 bytes, or Base64, up to `CryptoStepOptions.MaxInputBytes` (1 MiB). Digests, codes
and signatures are written as Base64, Base64Url or hexadecimal. The data of a request is kept in the history of the
run, so a secret does not belong in it.

The two checking steps return `Valid = false` for a code or signature that is wrong or cannot be decoded. A key that
is missing, has another usage or does not fit the algorithm makes the step fail. No failure or log line holds a key,
a secret reference or the data.

## Keys

A key serves one usage only.

| Usage | Value behind the reference |
|-------|----------------------------|
| `Mac` | Any text; the key is its UTF-8 bytes, without Base64 decoding |
| `Sign` | Private key in PEM, not encrypted |
| `Verify` | Public key in PEM; a private key is refused |

The key must fit the algorithm of the request:

| Algorithm | Key | Signature |
|-----------|-----|-----------|
| `RS256` | RSA, 2048 bits or more | PKCS #1 v1.5 with SHA-256 |
| `PS256` | RSA, 2048 bits or more | PSS with SHA-256 and a salt of 32 bytes |
| `ES256` | ECDSA on P-256 | The two numbers side by side, 64 bytes (not DER) |
| `ES384` | ECDSA on P-384 | The two numbers side by side, 96 bytes (not DER) |

Certificates are not read: give the public key itself.

## Guide

[Cryptography steps and signed webhooks](https://saileshbellamkonda.github.io/dotnet-projects/workflow/crypto-and-webhook-send.html)
