# Test cases: HttpClient integration

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. The server is a
fake message handler. `LODE` stands for `application/vnd.goldbull.lode`.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-HTTP-001 Content

- Clause: 10 §6, §1
- Input: `LodeContent<Drawing>`.
- Expected: `Content-Type: LODE` and the body `name:"wheel";shape:@Circle({r:2.5})` in UTF-8 without a byte order mark.

## TC-HTTP-002 Get and post

- Clause: 10 §6
- Input: `GetFromLodeAsync` of a `LODE` response; `PostAsLodeAsync` of a `Drawing`.
- Expected: The value; the request carries the body of TC-HTTP-001.

## TC-HTTP-003 Failure status with problem details

- Clause: 10 §6, §4
- Input: A 400 `application/problem+json` with one GBLD0302 diagnostic.
- Expected: `LodeHttpException`, an `HttpRequestException` with status 400 and that code, line and column.

## TC-HTTP-004 Failure status without problem details

- Clause: 10 §6
- Input: A 502 `text/html`; a 500 whose problem body is 17 MiB.
- Expected: `LodeHttpException` without diagnostics; the body is read no further than the size limit.

## TC-HTTP-005 Response that cannot be read or bound

- Clause: 10 §6; GBLD0302; GBLD0306
- Input: A 200 `LODE` body with a duplicate key; one with an unregistered tag.
- Expected: `LodeHttpException` with GBLD0302 and with GBLD0306.

## TC-HTTP-006 Response is untrusted

- Clause: 10 §6; 05 §3; GBLD0301
- Input: A body with `%schema "https://x/y"`; a body with `v: (1)`.
- Expected: The first binds and nothing else is requested; the second is GBLD0301.

## TC-HTTP-007 Response size limit

- Clause: 10 §6; 05 §2; GBLD0010
- Input: A gzip response that expands past 16 MiB, decompression on; an endless body with `Content-Length` 10.
- Expected: `LodeHttpException` with GBLD0010, after reading at most `MaxDocumentBytes` plus one buffer.

## TC-HTTP-008 Response that is not Lode

- Clause: 10 §6
- Input: A 200 `application/json` body that would also parse as Lode.
- Expected: `LodeHttpException`; the body is not read as Lode.

## TC-HTTP-009 Cancellation

- Clause: GoldBull design
- Input: A cancelled token during the body read.
- Expected: `OperationCanceledException`.

## TC-HTTP-010 Refit adapter

- Clause: 10 §6
- Input: A Refit interface configured with `LodeContentSerializer`: one call that sends a `Drawing`, one that returns it.
- Expected: The request body is that of TC-HTTP-001 and the response binds.

## TC-HTTP-011 Credentials are not logged

- Clause: 10 §6
- Preconditions: A client with `AddLode` on its builder and every log level captured.
- Input: A request with `Authorization`, `Cookie` and `Proxy-Authorization`; a response with `Set-Cookie`.
- Expected: No log record holds any of the four values.
