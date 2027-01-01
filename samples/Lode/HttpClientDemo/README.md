# Lode HttpClient sample

A typed `HttpClient` that sends and receives Lode, against a small server that the program starts in the same process.

- `CatalogClient` uses `GetFromLodeAsync`, `PostAsLodeAsync` and `ReadFromLodeAsync`.
- `AddLode` on the client registration makes the client ask for Lode and bounds what it buffers.
- A failed call raises `LodeHttpException`, with the status and the diagnostics of the server. The server takes small
  bodies only, so that the last call is refused.

## Run

From the repository root:

```bash
dotnet run --project samples/Lode/HttpClientDemo/Lode.Sample.HttpClientDemo.csproj
```

## Sample output

```text
get 1: Product { Id = 1, Name = Anvil, Price = 49.50 }
add 2: Product { Id = 2, Name = Rope, Price = 7.25 }
get 2: Product { Id = 2, Name = Rope, Price = 7.25 }
get 9: failed with status 404
add 3: failed with status 413
  GBLD0010 document is larger than 64 bytes
```
