# GoldBull.Lode.Http

HttpClient integration of Lode: request content, `GetFromLodeAsync` and `PostAsLodeAsync`, a Refit content serializer and
a client registration that logs no credential. A response is read as input from an untrusted sender, and no more than the
size limit of the serializer context is read.

The behaviour is described in the
[Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/10-http-and-aspnetcore.html).

## Install

```sh
dotnet add package GoldBull.Lode.Http
```

## Use

```csharp
services.AddHttpClient("shapes", client => client.BaseAddress = new Uri("https://api.example/"))
	.AddLode(context);

Drawing drawing = await client.GetFromLodeAsync<Drawing>("shapes/1", context, cancellationToken);
```

The package is compatible with native AOT. With Refit, use the clients that its source generator makes
(`RestService.ForGenerated`), and pass `new LodeContentSerializer(context)` in the settings. Refit itself reads the body
of a failure status into its `ApiException`, without the limits of this package.
