# Lode: HTTP and ASP.NET Core

This chapter defines how Lode documents travel over HTTP and what the .NET integration packages provide:
`GoldBull.Lode.AspNetCore` for servers and `GoldBull.Lode.Http` for clients. The words MUST, MUST NOT, SHOULD and MAY
in capitals have the meanings of BCP 14. Examples are non-normative.

## 1. Media type

The media type of a Lode document is `application/vnd.goldbull.lode`. A format built on Lode MAY use a media type with
the suffix `+lode`, and a reader of Lode bodies MUST accept it.

| Parameter | Values | Meaning |
|---|---|---|
| `profile` | `data` (default), `full` | the [profile](05-profiles-and-safety.md#1-the-two-profiles) the body was written for |
| `charset` | `utf-8` | optional; any other value MUST be refused |

A body is UTF-8. A response body MUST be a data-profile document.

## 2. Requests

A server reads a request body as input from an [untrusted sender](05-profiles-and-safety.md#3-untrusted-input):

- It reads the body under the data profile. A program MAY allow the full profile for an endpoint whose senders it trusts.
- A request body gets no host function and no import, on every endpoint and under either profile. A server gives the
  reader no host functions and no resolver, so a call of a host function is `GBLD0405` and an import is `GBLD0410`.
- It MUST NOT resolve a `%schema` directive. The reader reports `GBLD0515`, a warning, and reads the rest of the body.
  The schema of an endpoint, when it has one, is chosen by the program.
- It enforces the [limits](05-profiles-and-safety.md#2-limits) while it reads, with the defaults below.
- It reads with `Lenient` and `RejectUnknownTags` off. An unknown tag still fails binding with `GBLD0306`. A program MAY
  set either option.

The defaults for request bodies are `LodeLimits.Request`. They differ from the general defaults in two members, and the
program MAY set any limit for the server or for one endpoint. The two members of the table are not raised by accident: a
server MUST lower them to the request defaults unless the program states that it takes larger requests
(`AllowLargerRequests`).

| Member | Request default |
|---|---|
| `MaxDocumentBytes` | 1048576 |
| `MaxNodes` | 100000 |

A server MUST stop reading a body at `MaxDocumentBytes`, counting the bytes it receives. Size alone does not bound the
time of a slow request. Kestrel ends one that stays below its `MinRequestBodyDataRate` (240 bytes a second after 5
seconds by default), and a program SHOULD also set a request timeout.

The profile that the program chose for the endpoint decides how the body is read. The `profile` parameter and the
`%profile` directive only state what the body was written for, and neither widens that choice:

| Endpoint | `Content-Type` | `%profile` | Result |
|---|---|---|---|
| data | `profile=full` | any | `415` |
| data | none or `data` | `full` | `GBLD0301` |
| full | any | `data` | read as data |
| full | any | none or `full` | read and evaluated |

A request without a `Content-Type` is refused with `415`.

```text
POST /shapes HTTP/1.1
Content-Type: application/vnd.goldbull.lode
Accept: application/vnd.goldbull.lode

name:"wheel";shape:@Circle({r:2.5})
```

## 3. Responses and negotiation

A Lode result is written when the request has no `Accept` header, or when `Accept` allows
`application/vnd.goldbull.lode`, a `+lode` type that the endpoint declares, `application/*` or `*/*`. Otherwise the
server answers `406`. A writer SHOULD use the compact form and the
[Stable writer mode](12-tags-and-polymorphism.md#5-writer-modes) by default. The `Content-Type` of the response is
`application/vnd.goldbull.lode`.

## 4. Errors

An error is reported as problem details (RFC 9457), with media type `application/problem+json`. The member
`diagnostics` is a list with one object per [diagnostic](08-diagnostics.md):

| Member | Content |
|---|---|
| `code` | `GBLDnnnn` |
| `severity` | `Info`, `Warning` or `Error` |
| `message` | the message of the diagnostic |
| `line`, `column`, `byteOffset` | the [position](08-diagnostics.md#9-positions); absent for a diagnostic without one, such as that of the size |
| `path` | the data path, when known |

| Status | Cause |
|---|---|
| `400` | the body has an `Error` diagnostic, from reading, binding or validation |
| `406` | the `Accept` header allows no Lode type |
| `413` | the body breaches `MaxDocumentBytes` (`GBLD0010`) |
| `415` | the `Content-Type` is missing or not a Lode type, or has a parameter the endpoint refuses |
| `500` | the fault is on the server |

The excerpt of a diagnostic repeats the input, so it is left out unless the program asks for it.

Only diagnostics of the request body are sent to the client. A diagnostic of a schema or of any other document that the
program loaded, and `GBLD0025`, `GBLD0029`, `GBLD0415` and `GBLD0511` to `GBLD0514`, can name internal paths and
addresses. For these the server answers `500` without `diagnostics` and writes them to its log only.

```json
{
  "type": "about:blank",
  "title": "Bad Request",
  "status": 400,
  "diagnostics": [
    { "code": "GBLD0302", "severity": "Error", "message": "duplicate key name", "line": 2, "column": 1, "byteOffset": 14 }
  ]
}
```

## 5. ASP.NET Core

### 5.1 Minimal APIs

Minimal APIs are the integration that is meant for native AOT.

| Type or method | Role |
|---|---|
| `LodeBody<T>` | a handler parameter that reads and binds the request body |
| `LodeResult<T>` | an `IResult` that negotiates and writes a value; `LodeResults` creates it |
| `AddLode` | registers the options, limits and serializer metadata |
| `WithLodeOptions` | changes the options for the endpoints of a builder |
| `LodeProblemDetails.FromDiagnostics` | makes the response of section 4 for diagnostics that the program has, such as those of its own validation |

`LodeAspNetCoreOptions`, which `AddLode` and `WithLodeOptions` pass to the program, has these members.

| Member | Default | Effect |
|---|---|---|
| `Profile` | `Data` | the profile under which bodies are read |
| `Limits` | `LodeLimits.Request` | the limits of a body |
| `AllowLargerRequests` | off | lets `MaxDocumentBytes` and `MaxNodes` exceed the request defaults |
| `Lenient`, `RejectUnknownTags` | off | as in section 2 |
| `IncludeDiagnosticExcerpts` | off | puts the excerpt into problem details |
| `SerializerContexts` | the context of `AddLode` | the metadata of the bound and written types |
| `MediaTypes` | none | the `+lode` types that `Accept` may name for a response |

```csharp
app.MapPost("/rules", (LodeBody<Rules> body) => LodeResults.Ok(body.Value))
    .WithLodeOptions(o => o.Profile = LodeProfile.Full);
```

A diagnostic of a body that was read under the full profile and could not be bound has a `path` but no position.

`LodeBody<T>` implements `IBindableFromHttpContext<LodeBody<T>>`, the
[custom binding contract of Minimal APIs](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/parameter-binding).
It applies section 2 in full. It takes the metadata of `T` from `HttpContext.RequestServices`, so the program registers
it once. When the body cannot be read or bound, the handler MUST NOT run and the client receives the problem details of
section 4.

A program that publishes with native AOT compiles its endpoints with the
[Request Delegate Generator](https://learn.microsoft.com/aspnet/core/fundamentals/aot/request-delegate-generator/rdg).
The generator does not supply Lode metadata: that comes from
[the source generator of Lode](11-dotnet-binding-and-aot.md#2-serializer-metadata).

### 5.2 MVC

`LodeInputFormatter` and `LodeOutputFormatter` are optional text formatters for MVC controllers. They follow sections 2
to 4. MVC registration (`AddControllers`) is annotated as requiring unreferenced code, so a publish with trimming or
native AOT warns about it. The two formatter classes are marked as requiring unreferenced and dynamic code, so they carry
no AOT claim; the rest of `GoldBull.Lode.AspNetCore` is compatible with native AOT.

## 6. HttpClient

| Type or method | Role |
|---|---|
| `LodeContent<T>` | an `HttpContent` that writes a value with the Lode media type |
| `GetFromLodeAsync`, `PostAsLodeAsync` | `HttpClient` extensions that read and write typed values |
| `ReadFromLodeAsync` | reads the value of a response, such as the one that `PostAsLodeAsync` returns |
| `ReadLodeResultAsync` | reads the value together with the warnings, such as `GBLD0515` |
| `LodeContentSerializer` | an implementation of the Refit `IHttpContentSerializer` |
| `AddLode` | on an `IHttpClientBuilder`: the client asks for Lode, buffers no more than the size limit of its serializer context and logs no credential |

Give `AddLode` and `LodeContentSerializer` the same serializer context. The limit of the first bounds what the
`HttpClient` buffers, the limit of the second what is read and bound. When they differ, a response that the client
buffers has to fit both, and one above the first fails with an `HttpRequestException` before the serializer sees it;
only the limit of the serializer applies to a response that is streamed.

A client treats a response body as input from an untrusted sender. It reads it under the data profile with the general
[default limits](05-profiles-and-safety.md#2-limits), ignores `%schema` and gives the reader no resolver and no host
function. The limits are larger than those for request bodies because the client chose the server it calls; a program MAY
lower them. It MUST stop reading at `MaxDocumentBytes`, counting the bytes it has after any decompression, and MUST NOT rely
on `Content-Length`. A response whose `Content-Type` is not a Lode type MUST NOT be read as Lode.

A failure raises `LodeHttpException`, which is an `HttpRequestException`:

- A response that cannot be read or bound carries its diagnostics.
- A status that does not signal success raises it before the body is bound. When the body is problem details, the
  exception carries the diagnostics of its `diagnostics` member, read under the same size limit. Otherwise it carries
  none.

A client that `AddLode` configures MUST NOT produce a log record that holds the value of `Authorization`, `Cookie`,
`Set-Cookie` or `Proxy-Authorization`. Its registration states the choice: it removes the default loggers of the client
factory or replaces them with loggers that redact these values.
