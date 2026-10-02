# Web.DTFx — a Durable Task server and its management UI

Two small ASP.NET Core hosts around the Durable Task Framework (DTFx) packages of the `LLL.DurableTask` family. They are
runnable demos, not packaged libraries. Their project files declare no project reference (the repository build adds
its foundation `CodeTools` project to every project): what they run comes from the `LLL.DurableTask.*`
NuGet packages.

| Project | Role | Listens on |
|---------|------|------------|
| `Backend` (`Web.DTFx.Backend`) | The Durable Task **server**: the storage API of a task hub, served over gRPC from in-memory EF Core storage. Workers and clients connect to it. | `https://localhost:9001` (HTTP/1.1 and HTTP/2), `http://localhost:9000` (HTTP/2 without TLS) |
| `Frontend` (`Web.DTFx.Frontend`) | The Durable Task **REST API** (`/api/v1/orchestrations`) and the browser **UI**, reading and writing the backend's task hub over gRPC. | `https://localhost:9002`, `http://localhost:9003` (launch profile) |

The backend keeps every orchestration in memory, so stopping it discards them. Both hosts answer `GET /health` with
`200 Healthy`.

## Run

```bash
# Terminal 1: the server. The HTTPS listener needs the ASP.NET Core development certificate (`dotnet dev-certs https`).
dotnet run --project samples/Web/DTFx/Backend

# Terminal 2: the management host; open https://localhost:9002 for the UI.
dotnet run --project samples/Web/DTFx/Frontend
```

A worker that registers orchestrations and activities connects to the same backend; see
[`samples/Web/NetTillerDTFxWorker`](../NetTillerDTFxWorker/README.md) for one.

## Configuration

| Setting | Host | Default | Meaning |
|---------|------|---------|---------|
| `Kestrel:Endpoints:Https`, `Kestrel:Endpoints:Http` | Backend | ports 9001 and 9000 | The two listeners (`appsettings.json`). Kestrel ignores `--urls` when endpoints are configured, so change a port with `--Kestrel:Endpoints:Https:Url=https://localhost:<port>`. |
| `Sample:BackendUrl` | Frontend | `https://localhost:9001` (macOS: `http://localhost:9000`) | The address of the backend. An `http://` address switches on unencrypted HTTP/2 (h2c) for the process. |

The plain-HTTP listener of the backend speaks HTTP/2 only, which is what gRPC needs without TLS (macOS has no ALPN
support in Kestrel, so TLS cannot negotiate HTTP/2 there). A client that speaks only HTTP/1.1 therefore reaches the
backend's `/health` on the HTTPS listener only.

## Security

These are local development hosts.

- The frontend turns the REST API's authorization off and allows any origin, so do not expose it beyond the local machine.
- The frontend accepts the backend's development certificate without trusting it, and only when the backend address is
  loopback. A remote backend address is validated normally.
- There are no credentials or secrets in either project.
