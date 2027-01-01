# SSH third-party extension sample

An extension written the way another company would write one. It references `Ssh.Abstractions`, `Ssh.Protocol` and,
for its middleware, `Ssh.Server`, and uses public types only.

**This is a sample, not a secure algorithm.** The cipher has not been reviewed. Do not use it to protect anything.

The forwarding protocol runs end to end in `test/ssh/Tunnels/Tcp` (`PrivateProtocolTests`). No test runs the other
four yet.

| Verb | Adds | Name |
|---|---|---|
| `AddSampleCipher` | a cipher that authenticates by itself | `aes256-gcm-sample@example.com` |
| `AddSampleSubsystem` | a subsystem that echoes | `echo@example.com` |
| `AddSampleForwarding` | a forwarding protocol over TCP, with its connector and listener | `sample-tcp@example.com` |
| `AddSampleAuditSink` | an audit sink that keeps events in memory | `sample-audit` |
| `AddSampleCommandMiddleware` | a server middleware that refuses a command line holding a control character | `sample-command-check` |

With the forwarding protocol added to both sides, an application opens a channel to a target that the server connects
to with `connection.OpenSampleForwardingAsync`. To have the server listen, it gives `SampleNames.FORWARDING_PROTOCOL` to
`ForwardRemoteAsync` of a client's connection (`ISshRemoteForwardingConnection`). The server still denies both until a
forwarding policy of the host allows them.

`AddSample` calls the first four:

```csharp
SampleAuditSink auditSink = new();
services.AddSsh().AddSample(auditSink);
```

The middleware is for a server, so it has a verb on the server's builder:

```csharp
services.AddSshServer().AddSampleCommandMiddleware();
```

It runs without being ordered. An application that orders its middleware places it as
`Use("GoldBull.Ssh.ThirdPartyExtension/sample-command-check")`, and removes it with `RemoveMiddleware`.
