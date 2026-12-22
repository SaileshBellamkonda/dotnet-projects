# SSH third-party extension sample

An extension written the way another company would write one. It references only `Ssh.Abstractions` and `Ssh.Protocol`
and uses public types only.

**This is a sample, not a secure algorithm.** The cipher has not been reviewed. Do not use it to protect anything.

The SSH libraries are still under development, so the sample compiles but does not run yet: their builders and verbs
throw `NotImplementedException`.

| Verb | Adds | Name |
|---|---|---|
| `AddSampleCipher` | a cipher that authenticates by itself | `aes256-gcm-sample@example.com` |
| `AddSampleSubsystem` | a subsystem that echoes | `echo@example.com` |
| `AddSampleForwarding` | a forwarding protocol over TCP, with its connector and listener | `sample-tcp@example.com` |
| `AddSampleAuditSink` | an audit sink that keeps events in memory | `sample-audit` |

`AddSample` calls all four:

```csharp
SampleAuditSink auditSink = new();
services.AddSsh().AddSample(auditSink);
```
