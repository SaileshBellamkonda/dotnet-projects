# GoldBull.Lode.AspNetCore

ASP.NET Core integration of Lode: request body binding and results for Minimal APIs, content negotiation, problem
details with diagnostic codes, and MVC formatters. A request body is read as input from an untrusted sender.

The behaviour is described in the
[Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/10-http-and-aspnetcore.html).

## Install

```sh
dotnet add package GoldBull.Lode.AspNetCore
```

## Use

```csharp
builder.Services.AddLode(new DrawingContext());

app.MapPost("/drawings", (LodeBody<Drawing> body) => LodeResults.Ok(body.Value));
```

`DrawingContext` is a serializer context that the Lode source generator fills. `WithLodeOptions` changes the profile or
the limits of one endpoint. The MVC formatters are not fit for trimming or native AOT, as MVC is not.
