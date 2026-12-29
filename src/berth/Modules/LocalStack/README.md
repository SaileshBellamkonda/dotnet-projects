# GoldBull.Berth.Modules.LocalStack

A throwaway LocalStack container, a local emulator of AWS services, for tests. The package is built on `GoldBull.Berth`
and is based on a modified copy of the LocalStack module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
LocalStackContainer localStack = new LocalStackBuilder("localstack/localstack:4.14.0").Build();

await localStack.StartAsync(cancellationToken);

string serviceUrl = localStack.GetConnectionString();
```

`GetConnectionString` returns the service URL for the AWS SDK. A client still needs credentials, any values will do, for
example in the environment variables `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY`. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Account and token:** LocalStack 4.15 and later, and the tag `latest`, need a LocalStack account. For such an image,
`Build` throws an `ArgumentException` unless you set the token with
`.WithEnvironment("LOCALSTACK_AUTH_TOKEN", token)`. The image `4.14.0` needs no account.

**Licence:** the image is not covered by the licence of this package. The LocalStack source of version 4.14.0 is
published under the Apache License 2.0; the image holds further software under its own licences, and later images come
under LocalStack's terms. Read the terms of the version that you use.

**Usage data:** the end user license agreement of version 4.14.0 says that LocalStack may contact servers for updates,
and may send error reports and anonymized usage data.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
