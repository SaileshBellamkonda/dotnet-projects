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

A server records each key exchange of a connection with its algorithms, later ones included, and a later one that does
not finish as a failure. Where a sink refuses the record of a later exchange, the server ends the connection; the new
keys are in use until it does. A client records its first key exchange only.

A server lets nobody log in until an authorization policy allows it, so register one too, for example with
`AddAccessPolicy`. Every refused login is audited.

## Changes of authorized keys

With the [publickey subsystem](identity.md#gss-api-and-the-publickey-subsystem) a user adds and removes their own keys
and certificates. Each such request gives an event of type `authorized-key`: the action is `add`, `remove`,
`add-certificate` or `remove-certificate`, with the SHA-256 fingerprint of the key or certificate and the namespace as
target when the request names one. The key itself, its comment and its other attributes are not recorded.

A change is recorded before it is made, and is not made when the event cannot be taken. A request that is refused by a
policy or a limit has the outcome denied, one that fails for another reason the outcome failure; both name the status of
the protocol in the property `status`. When the store fails after the change was recorded, a failure follows the
success.

## Keep secrets out of stored commands

A server, a client and the broker record command lines. A server stores the line of an `exec` request in audit events, and so in syslog, in the header of a session
recording and in the record of an approval. A command line can hold a password or a token. Register an
`ISshCommandRedactor` to mask them:

```csharp
services.AddSshServer().UseCommandRedactor("my-app", new MyCommandRedactor());
```

`Redact` gets the line as the client sent it and returns what is stored. The command handler, the authorization policies
and the approver get the line as sent. When the redactor throws or returns `null`, `[command not recorded]` is stored
instead. Without a redactor the whole line is stored.

A client records the commands it sends, so register its redactor as well:

```csharp
services.AddSshClient().UseCommandRedactor("my-app", new MyCommandRedactor());
```

For the broker, register it on the builder that `AddSshBroker` returns; it covers what the broker records and what the
broker's client records. A broker made with its constructor takes the redactor as an argument.

The redactor covers what is stored as the command. It does not change what a program writes to its terminal or reads
from it, which a session recording holds.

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

## Export to syslog

`Ssh.Audit.Syslog` adds a sink that sends each event to a syslog collector as an RFC 5424 message.

```csharp
services.AddSshServer().ConfigureGovernance(governance =>
{
    governance.AddSyslogExport("my-app", options =>
    {
        options.Host = "collector.example.com";
        options.EnterpriseNumber = 32473; // yours: 32473 is the number reserved for examples
    });
});
```

`Host` and `EnterpriseNumber` are required. The number is the private enterprise number that names the structured data;
the library has none of its own, and a host without one does not start.

- **Transport.** TLS to port 6514 by default. `Transport = SshSyslogTransportKind.Udp` sends one datagram a message to
  port 514, unprotected and unconfirmed; use it only on a network you trust not to lose or read them.
- **Collector certificate.** It has to chain to a root of the system or of `TrustedRoots` and name `Host`, or match one
  of `CertificateFingerprints` (`sha-1:...` or `sha-256:...`), in which case nothing else of it is checked.
  `ClientCertificate` is shown to a collector that asks for one.
- **Message.** The structured data holds `meta` (`sequenceId`), `event@N` (who, from where, what), `properties@N` and,
  under the audit trail, `chain@N`. Values are escaped, so text of a peer adds no field and no line. A message over
  `MaximumMessageLength` (8192 over TLS, 1180 over UDP) has its longest values cut and is marked `shortened="true"`;
  check such a chain with `VerifyLinks`.
- **Outage.** Up to `QueueCapacity` messages wait (10000) while the exporter tries again every `ReconnectDelay`
  (5 seconds). Further ones are dropped, and an `events-lost` event says how many. The queue is in memory: what waits is
  lost when the process ends, apart from what can be sent in the last two seconds.
- **Shutdown.** An exporter that stops with events dropped logs their number as event 17604, and `DroppedMessages`
  counts what was still queued. The audit trail does the same for events its sinks did not take, as event 17603.
- **Log record.** A send that fails is logged as event 17602 with the type of the error, once until a send succeeds
  again. Over UDP only a failure on this machine shows, such as a name that cannot be resolved.
- **No acknowledgement.** Syslog confirms nothing, so a message sent while a connection is being lost can vanish. The
  collector sees a gap in `sequenceId`.

## Certificate properties

When a user authenticates with an X.509 certificate (`Ssh.Certificates.X509`), the audit event of the attempt has two
properties, in syslog under `properties@N`:

| Property | Value |
|----------|-------|
| `certificate-issuer` | the distinguished name of the issuer |
| `certificate-serial-number` | the serial number in hexadecimal |

They are there for a refused attempt too, where they are only what the offered certificate claims. Properties that an
authentication method adds are bounded: an event takes the first 16 by name, leaves out a name of over 64 characters and
cuts a value to 512 characters, ending it with `...`.

