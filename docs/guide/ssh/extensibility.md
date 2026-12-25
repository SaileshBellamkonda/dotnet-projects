# Extending SSH

The libraries are extended the way NetTiller is: a package adds a feature with a verb on the client or server builder or
one of its scopes. The contracts carry bytes, so an implementation needs no .NET key type. There is no plugin manifest or
assembly scanning, so trimming and native AOT keep working.

| Verb | Effect |
|---|---|
| `Use` | selects the one implementation of an exclusive seam, such as a signer, a verifier or a carrier |
| `Add` | registers one more item, such as a cipher, a method, an audit sink or a subsystem |
| `Remove` | takes an item out, built-ins included |
| `Update` | changes settings in place |

The scopes are `ConfigureAlgorithms`, `ConfigureAuthentication`, `ConfigureGovernance`, `ConfigureObservability`,
`ConfigureTransport`, `ConfigureChannels` and `ConfigureForwarding`. Each verb takes the owner's name. A package that adds
a name again changes nothing when the item is equal to the first, and stops the host when it differs. A start-up check
reports every mistake at once. `AddSsh` gives each client or server name a registry of its own.

## Writing an extension

The sample in `samples/Ssh/ThirdPartyExtension` is written the way another company would write one: it references only
`Ssh.Abstractions` and `Ssh.Protocol` and uses public types only. It adds a cipher, a subsystem, a forwarding protocol and
an audit sink.

⚠️ Its cipher has not been reviewed. Do not use it to protect anything.

A verb of a package checks that it was built for the contract it uses, then calls a public verb. The sample's cipher and
audit sink:

```csharp
public static ISshAlgorithmsBuilder AddSampleCipher(this ISshAlgorithmsBuilder scope)
{
    SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
    return scope.AddCipher(SampleNames.OWNER, new SampleCipherAlgorithm());
}

public static ISshGovernanceBuilder AddSampleAuditSink(this ISshGovernanceBuilder scope, SampleAuditSink sink)
{
    SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
    return scope.AddAuditSink(SampleNames.OWNER, SampleNames.AUDIT_SINK, sink);
}
```

`AddSample` calls all four verbs: `services.AddSsh().AddSample(new SampleAuditSink())`. A sink is registered under a
name, so it can be removed again. See [the audit trail](audit.md) for what it receives.

## Algorithms from another library

`samples/Ssh/BouncyCastleAlgorithms` plugs `curve25519-sha256`, `diffie-hellman-group14-sha256`, Ed25519 and
ChaCha20-Poly1305 in through the public contracts, with the primitives of `BouncyCastle.Cryptography` (MIT licence). The
SSH formats are written from their specifications.

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddBouncyCastleAlgorithms());
```

A custom implementation takes the same path: implement the contract (`ISshKeyExchangeAlgorithm`, `ISshKeyType`,
`ISshPublicKeyAlgorithm`, `ISshCipherAlgorithm` or `ISshMacAlgorithm`) and register it with the matching `Add` verb.

⚠️ This is sample code, not reviewed cryptography. Review it before you rely on it.

A key exchange method sends its messages into a queue of the connection: `SendAsync` does not wait until a message is
written. More than 1024 waiting writes end the connection with a protocol error, although the peer behaves. A method
with many messages therefore receives from the peer in between and never sends anything near 1024 in a row.

## Checking a plug-in

`Ssh.Testing` holds contract scenario sets: the checks every implementation of a contract passes. Each scenario has a
`Name`, the `Clause` it checks and `RunAsync`, so any test framework can run them.

| Set | Subject |
|---|---|
| `SshCipherContractScenarios.All` | an `ISshCipherAlgorithm` |
| `SshMacContractScenarios.All` | an `ISshMacAlgorithm` |
| `SshKeyExchangeContractScenarios.All` | an `ISshKeyExchangeAlgorithm`, run with both sides in memory |
| `SshAuditSinkContractScenarios.All` | an `ISshAuditSink`, through an `ISshAuditSinkContractHarness` |

```csharp
foreach (SshContractScenario<ISshCipherAlgorithm> scenario in SshCipherContractScenarios.All)
{
    await scenario.RunAsync(new SampleCipherAlgorithm(), cancellationToken);
}
```

A scenario that does not apply to what it is given passes. The scenarios cannot tell whether a cipher or MAC computes
what its specification says: check that with the specification's test vectors.

`Ssh.Testing` also has test doubles: `SshFakeServer` answers commands and password logins from a script and is reached in
memory, `SshFakeClient` sends the messages a test gives it, and `SshTestLink` is an in-memory connection that can
fragment, delay or cut.
