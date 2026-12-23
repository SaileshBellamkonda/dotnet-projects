# SSH audit trail

The SSH client and server record audit events: who used which key from where to where. `Ssh.Audit` chains those events,
so that a change to a stored one shows, and queues them for your sinks. The library is under development and no package
is published yet, so these names can still change.

```csharp
services.AddSshServer().ConfigureGovernance(governance =>
{
    governance.AddAuditTrail("my-app");
    governance.AddAuditSink("my-app", "store", new MyAuditSink());
});
```

A sink implements `ISshAuditSink`. It gets every event together with its `SshAuditChainLink`: keep both, as an
`SshAuditRecord`, if the chain is to be checked later.

## The chain

Each event has a sequence number, from 1, and a digest: SHA-256 over the event and the digest of the one before it.

- `SshAuditTrail.Head` is the number and the digest of the newest event. Keep it apart from the stored events.
- A trail starts a new chain. To go on with the earlier one after a restart, set `SshAuditOptions.ResumeFrom` to the
  newest point the store holds.

## Check a chain

```csharp
SshAuditVerification result = SshAuditChainVerifier.Verify(records, head);
```

The result names the first event that does not hold: `Altered` when its content is not what its digest was taken over,
`NotLinked` when something before it was removed, moved or put in, and `TailMissing` when the events end before the head.
`VerifyLinks` checks the numbers and digests alone, for events whose content was shortened on the way.

## Check from a link

The check stops at the first fault, and without more it starts at event 1. To check a later part, after a gap or after
old events were put away, give the link that part follows:

```csharp
SshAuditChainHead link = new() { Sequence = last.Event.Sequence, Digest = last.Chain.Digest };
SshAuditVerification result = SshAuditChainVerifier.Verify(laterRecords, head, link);
```

`last` is the newest event before the part, as you trust it. A part that does not follow the link is reported at its
first event, never skipped over. A sink that lost an event does not have the link to go on from; its store gives it, as
the number before the next event and that event's previous digest. Such a link shows only that the part holds together,
so check the part against a head you kept apart.

## What the chain does not show

The digest is plain SHA-256. It has no key and nothing is signed, so it says nothing about who wrote a chain:

- Whoever can rewrite the store can compute the chain again. Only a head kept where they cannot write shows that.
- Events cut off the end that were recorded after your newest head was taken are not seen.

The library does not sign or publish a head. That is the host's job: sign it, or copy it to a system that the writers of
the store cannot change.
