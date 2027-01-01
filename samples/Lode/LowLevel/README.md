# Lode low-level sample

Works with a document without any C# types of its own.

- `Utf8LodeReader` reads `service.lode` into the document model, and reports problems as diagnostics.
- The program walks the `LodeNode` tree and prints every value with its path and kind.
- The nodes are immutable, so an edit makes a new map or list.
- `LodeWriter` writes the pretty form and `CompactWriter` the compact one. Neither keeps comments.

## Run

From the repository root:

```bash
dotnet run --project samples/Lode/LowLevel/Lode.Sample.LowLevel.csproj
```

## Sample output

```text
Values:
  name (String) = "web"
  replicas (Integer) = 2
  timeout (Duration) = 30s
  started (Timestamp) = 2026-12-01T08:00:00Z
  endpoints[0]@Http.port (Integer) = 80
  endpoints[1]@Http.port (Integer) = 443
  endpoints[1]@Http.tls (Boolean) = true

Edited:
name: "web"
replicas: 3
timeout: 30s
endpoints: [
  @Http({
    port: 80
  })
  @Http({
    port: 443
    tls: true
  })
  @Http({
    port: 9090
  })
]
owner: "platform"

Compact:
name:"web";replicas:3;timeout:30s;endpoints:[@Http({port:80}),@Http({port:443;tls:true}),@Http({port:9090})];owner:"platform"

A broken document:
  Error GBLD0302 at line 2, column 1: duplicate key name
```
