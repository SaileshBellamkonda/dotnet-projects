# GoldBull.Berth.Modules.Seq

A throwaway Seq container for tests, a log server by Datalust. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Seq module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

## Licence terms: read them before you use this module

Seq is commercial software of Datalust under the Seq End User Licence Agreement. The image holds it in
`seqsvr/wwwroot/doc/License.rtf`.

- **Setting `ACCEPT_EULA=Y` accepts the agreement.** The module does not set it for you: `Build` throws unless you call
  `WithAcceptLicenseAgreement(true)`. With that call you accept the agreement, and if you act for an employer or another
  organization, you state that you may bind it.
- The licence is for the tier that you select, and paid tiers cost a fee. See <https://datalust.co/pricing>.
- **The Individual tier does not allow the software to be accessed by, or used on behalf of, any other person.** Check
  whether a shared build server or a team fits your tier.

This repository accepts no agreement: **it does not run the container tests of this module**, neither in CI nor in its
own development, so the module is built and not proven against a running Seq here.

## Use

```csharp
SeqContainer seq = new SeqBuilder("datalust/seq:2025.2@sha256:868a12e93ec0b8c993767a7dd4cd6c8ebc441511c79e4cfac66c911f62d4db65")
    .WithAcceptLicenseAgreement(true)
    .Build();

await seq.StartAsync(cancellationToken);

string endpoint = seq.GetEndpoint();
```

The module turns authentication off (`SEQ_FIRSTRUN_NOAUTHENTICATION=true`), so use the container for tests only and send
it no secrets. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
