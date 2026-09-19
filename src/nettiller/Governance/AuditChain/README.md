# GoldBull.NetTiller.Governance.AuditChain

Writes the NetTiller audit events as a hash chain: one NDJSON record per event, each linked to the one before with
SHA-256. A verifier reports the first record that was edited, deleted, moved or repeated.

## Install

```shell
dotnet add package GoldBull.NetTiller.Governance.AuditChain
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureGovernance(governance => governance.AddHashChainedAudit(
        () => new FileStream(auditPath, FileMode.Append, FileAccess.Write, FileShare.Read)));
```

A new chain needs a new or empty destination. To continue a chain after a restart, verify the old records first and
register with their head instead:

```csharp
AuditChainVerification old;

await using (FileStream records = File.OpenRead(auditPath))   // closed before the sink opens the file
{
    old = await AuditChainVerifier.VerifyAsync(records, cancellationToken);
}

if (!old.IsValid)
{
    throw new InvalidOperationException(old.Message);
}

builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureGovernance(governance => governance.AddHashChainedAudit(openForAppend, old.Head));   // openForAppend: a Func<Stream>
```

`IAuditChainStatus` exposes the current `Head`, and whether records were dropped. Store the head somewhere else: without
it, removal of the last records cannot be detected. Use one writer for each destination.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).

## Documentation

[Governance packages guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04d-governance-packages.md)
