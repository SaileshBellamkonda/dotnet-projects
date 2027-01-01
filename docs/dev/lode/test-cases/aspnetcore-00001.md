# Test cases: ASP.NET Core integration

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Each case runs
against an in-memory test server with `AddLode` and a Minimal API endpoint that takes `LodeBody<T>`. `LODE` stands for
`application/vnd.goldbull.lode`. `Drawing` is the sample of chapter 11 section 3.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-ASPNET-001 Bind a request body

- Clause: 10 §2, §5.1
- Input: `POST` with `Content-Type: LODE` and `name:"wheel";shape:@Circle({r:2.5})`.
- Expected: The handler receives the `Drawing`.

## TC-ASPNET-002 Accepted content types

- Clause: 10 §1
- Input: `LODE`, `LODE; charset=UTF-8`, `LODE; profile=data`, `application/x+lode`.
- Expected: Each binds.

## TC-ASPNET-003 Refused content types

- Clause: 10 §1, §2, §4
- Input: No `Content-Type`, `application/json`, `LODE; charset=iso-8859-1`, `LODE; profile=full` on a data endpoint.
- Expected: 415, and the handler does not run.

## TC-ASPNET-004 Profile of the endpoint decides

- Clause: 10 §2; GBLD0301
- Input: A data endpoint with a `%profile full` body; a full endpoint with `%profile data` and `a: (1)`; a full endpoint
  with `a: (1)`.
- Expected: 400 with GBLD0301; 400 with GBLD0301; bound with 1.

## TC-ASPNET-005 No host function or import from a request

- Clause: 10 §2; GBLD0405; GBLD0410
- Preconditions: The program has registered a host function and an import resolver; the endpoint allows full.
- Input: A body that calls `host.env`; a body with `import "x" as y`.
- Expected: 400 with GBLD0405 and with GBLD0410; neither is invoked.

## TC-ASPNET-006 Schema directive is ignored

- Clause: 10 §2; 07 §8; GBLD0515
- Preconditions: A resolver is registered.
- Input: A valid body with `%schema "https://attacker.example/s.lode"`.
- Expected: The handler runs, the resolver is not called, and `LodeBody<T>.Diagnostics` holds one warning GBLD0515 at
  1:1.

## TC-ASPNET-007 Request size cap

- Clause: 10 §2; GBLD0010
- Input: A body of 1048576 bytes; one of 1048577; a chunked body without a length that never ends.
- Expected: The first is read; the others give 413 with GBLD0010 after at most 1048577 bytes are read.

## TC-ASPNET-008 Request node and depth limits

- Clause: 10 §2; 05 §2; GBLD0012; GBLD0011
- Input: A list of 100001 values; 65 nested lists.
- Expected: 400 with GBLD0012 and with GBLD0011.

## TC-ASPNET-009 Limits set by the program

- Clause: 10 §2
- Input: `MaxDocumentBytes` 16 for one endpoint and a 32 byte body; another endpoint keeps the default.
- Expected: 413 on the first only.
- Also: an endpoint's `MaxDocumentBytes` and `MaxNodes` above those of `LodeLimits.Request` are lowered to them, so a
  body of 1048577 bytes still gets 413; with `AllowLargerRequests` set, the larger limits apply.

## TC-ASPNET-010 Response form

- Clause: 10 §3; 12 §5
- Input: `LodeResults` of a `Drawing`, no `Accept`.
- Expected: 200, `Content-Type: LODE`, body `name:"wheel";shape:@Circle({r:2.5})`.

## TC-ASPNET-011 Negotiation

- Clause: 10 §3, §4
- Input: `Accept` of `LODE`, `application/*`, `*/*`, `text/html, */*;q=0.1`, `application/json`, `LODE;q=0`.
- Expected: The first four get the result; the last two get 406.

## TC-ASPNET-012 Problem details for a read error

- Clause: 10 §4; GBLD0302
- Input: The body `name:"a"` LF `name:"b"`.
- Expected: 400 `application/problem+json` with `status` 400 and one `diagnostics` item: `GBLD0302`, `Error`,
  `duplicate key name`, line 2, column 1, byteOffset 9, and no excerpt.

## TC-ASPNET-013 Problem details for a binding error

- Clause: 10 §4; 12 §4; GBLD0306
- Input: `name:"w";shape:@Triangle({a:1})`.
- Expected: 400 with GBLD0306 and a `path`; the handler does not run.

## TC-ASPNET-014 Excerpt on request

- Clause: 10 §4
- Preconditions: `LodeAspNetCoreOptions.IncludeDiagnosticExcerpts` is on.
- Input: The body of TC-ASPNET-012.
- Expected: The item also has the excerpt.

## TC-ASPNET-015 Server side faults

- Clause: 10 §4
- Preconditions: An endpoint that validates against a schema that fails to resolve.
- Input: A valid body.
- Expected: 500 without `diagnostics`; the diagnostic is in the server log only.

## TC-ASPNET-016 MVC formatters

- Clause: 10 §5.2
- Preconditions: A controller with `LodeInputFormatter` and `LodeOutputFormatter`.
- Input: The request of TC-ASPNET-001, then a body with a duplicate key, then `Accept: text/plain` only.
- Expected: The action receives the `Drawing` and answers in `LODE`; 400 with GBLD0302; 406 when
  `ReturnHttpNotAcceptable` is set.
