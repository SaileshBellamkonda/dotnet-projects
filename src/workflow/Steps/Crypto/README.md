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
