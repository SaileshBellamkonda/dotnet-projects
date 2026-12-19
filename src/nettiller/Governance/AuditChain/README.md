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

## Record formats

A record of an operation of the command line is of format `/1`. A record of an event that has a protocol, an operation
name or an access is of format `/2` and signs those three too. Such events come from typed operations and from a
configuration read with a command that the caller chose, whose access is `Write`. One chain can hold both, and the
verifier reads both. No member of a line names its format: the format is part of the hash, so a record that is changed
from one to the other does not verify.

A verifier of 3.0.0-alpha.3 or earlier does not know `/2` and reports such a record as malformed. Verify a chain with a
package at least as new as the one that wrote it.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).

## Documentation

[Governance packages guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/04h-governance-packages.html)
