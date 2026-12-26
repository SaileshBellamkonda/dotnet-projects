# GoldBull.Berth.Modules.DynamoDb

A throwaway DynamoDB Local container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy
of the DynamoDb module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
DynamoDbContainer dynamoDb = new DynamoDbBuilder("amazon/dynamodb-local:1.21.0").Build();

await dynamoDb.StartAsync(cancellationToken);

string serviceUrl = dynamoDb.GetConnectionString();
```

`GetConnectionString` returns the service URL for the AWS SDK. A client still needs credentials, any values will do, for
example in the environment variables `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY`. A container engine with the
`docker` command line has to be installed.

**Licence:** the image is Amazon's software and comes under Amazon's own licence terms, not under the licence of this
package. Read them before you use it.
