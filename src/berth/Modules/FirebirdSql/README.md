# GoldBull.Berth.Modules.FirebirdSql

A throwaway Firebird database container for tests. The package is built on `GoldBull.Berth` and is based on a modified
copy of the Firebird module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
FirebirdSqlContainer firebird = new FirebirdSqlBuilder("jacobalberty/firebird:v4.0.2").Build();

await firebird.StartAsync(cancellationToken);

string connectionString = firebird.GetConnectionString();
```

A container engine with the `docker` command line has to be installed. The module is made for the
`jacobalberty/firebird` images.
