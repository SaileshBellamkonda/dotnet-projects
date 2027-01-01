# Lode minimal API sample

An ASP.NET Core minimal API over an in-memory list of books that reads and writes Lode or JSON.

- The `Content-Type` of a request picks the reader: `application/vnd.goldbull.lode` or `application/json`. Any other is
  refused with `415`.
- The `Accept` header picks the writer: JSON when it names `application/json`, otherwise Lode, with `406` when it allows
  neither.
- Errors are problem details when the client accepts them, and otherwise plain text, as the `415` below shows. Those of
  a Lode body that cannot be read or bound carry the Lode diagnostics.

| Route | Does |
|---|---|
| `GET /books/{id}` | returns a book, or `404` |
| `POST /books` | adds a book: `201`, `409` when the identifier is taken, `400` when the body cannot be read |

## Run

From the repository root, start the server (`http://localhost:5000` unless configured otherwise):

```bash
dotnet run --project samples/Lode/MinimalApi/Lode.Sample.MinimalApi.csproj
```

Or let it start on a free loopback port, send itself good and bad requests in both formats, print them and exit:

```bash
dotnet run --project samples/Lode/MinimalApi/Lode.Sample.MinimalApi.csproj -- --demo
```

## Sample output

A part of the `--demo` output:

```text
> GET /books/1  Accept: application/vnd.goldbull.lode
< 200 application/vnd.goldbull.lode
id:1;title:"Dune";published:1965-08-01;tags:["fiction","classic"]

> GET /books/1  Accept: application/json
< 200 application/json
{"id":1,"title":"Dune","published":"1965-08-01","tags":["fiction","classic"]}

> POST /books  Accept: application/vnd.goldbull.lode  Content-Type: application/vnd.goldbull.lode
id: "four"; title: "Ulysses"; published: 1922-02-02; tags: []
< 400 application/problem+json
{"type":"about:blank","title":"Bad Request","status":400,"diagnostics":[{"code":"GBLD0308","severity":"Error","message":"value does not fit Int32","line":1,"column":5,"byteOffset":4,"path":"id"}]}

> POST /books  Accept: application/vnd.goldbull.lode  Content-Type: text/plain
id: 4
< 415 text/plain
Status Code: 415; Unsupported Media Type
```
