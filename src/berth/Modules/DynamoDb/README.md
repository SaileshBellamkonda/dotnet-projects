# GoldBull.Berth.Modules.DynamoDb

A throwaway DynamoDB Local container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the DynamoDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
DynamoDbContainer dynamoDb = new DynamoDbBuilder("amazon/dynamodb-local:1.21.0@sha256:bd10279256d657b3637862ab813b3b7f1c3438395ac318ccd99b62c17f35d2d3").Build();

await dynamoDb.StartAsync(cancellationToken);

string serviceUrl = dynamoDb.GetConnectionString();
```

`GetConnectionString` returns the service URL for the AWS SDK. A client still needs credentials, any values will do, for
example in the environment variables `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY`. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is Amazon's software under the DynamoDB Local License Agreement, not under the licence of this
package. It allows use only for your internal business purposes and in connection with AWS services, and it says: "You
may not use the Software if you do not have an AWS account in good standing." Read it before you use this module. For
this reason this repository builds the tests of this module and does not run them.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
