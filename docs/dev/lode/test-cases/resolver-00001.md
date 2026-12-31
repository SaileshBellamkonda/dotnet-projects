# Test cases: schema references and resolvers

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. File cases run
in a temporary folder that is the only allowed root. Address cases use a fake message handler and a fake name lookup, so
no case opens a network connection. A blocked case also asserts that nothing was requested or read.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-RESOLVE-001 No resolver

- Clause: 07 §8; 05 §4; GBLD0511
- Input: `%schema "a.lode#T"` with no resolver registered.
- Expected: GBLD0511 at the argument.
- Also: a document without `%schema` given to `LodeSchema.ValidateReferencedAsync` is GBLD0511.

## TC-RESOLVE-002 Type selection

- Clause: 07 §8; GBLD0510
- Input: A reference with `#Config`; one without a fragment where the program names `Config`; one with neither; `#Nope`.
- Expected: The first two validate; the last two are GBLD0510.

## TC-RESOLVE-003 File under a root

- Clause: 05 §4; 07 §8
- Input: `./orders.schema.lode#Config`, relative to a document inside the root.
- Expected: The schema loads and validates.

## TC-RESOLVE-004 Relative reference without a location

- Clause: 05 §4; GBLD0511
- Input: A relative reference in a document read from bytes.
- Expected: GBLD0511.

## TC-RESOLVE-005 Path escapes

- Clause: 05 §4; 07 §8; GBLD0512
- Input: `../outside.lode`, an absolute path outside the root, `sub/../../outside.lode`, a sibling folder whose name
  starts with the root name; each once with the target present and once absent.
- Expected: GBLD0512 each time, the same whether the file exists.
- Also: on Windows a reference with a device name, a colon after the drive or a name ending in a dot or blank is
  refused; on macOS paths are compared without case.

## TC-RESOLVE-006 Symbolic link out of the root

- Clause: 05 §4; GBLD0512
- Input: A link inside the root that points to a file outside it, and a linked folder.
- Expected: GBLD0512.

## TC-RESOLVE-007 Empty allow-list

- Clause: 05 §4; GBLD0512
- Input: A file resolver without roots and an address resolver without hosts.
- Expected: GBLD0512 for every reference.

## TC-RESOLVE-008 Missing file and oversize file

- Clause: 07 §8; GBLD0511; GBLD0514
- Preconditions: `MaxSchemaBytes` is 1024.
- Input: A missing file under the root; a file of 100 MiB under the root.
- Expected: GBLD0511; GBLD0514 with less than 1 MiB allocated.
- Also: a file of length 0 is returned as empty without being opened, so a pipe or device is never opened.

## TC-RESOLVE-009 Allowed https fetch

- Clause: 05 §4
- Input: `https://schemas.example.com/o.lode#Config`, served as `application/vnd.goldbull.lode`, then as
  `application/x+lode`.
- Expected: Both load.

## TC-RESOLVE-010 Wrong media type

- Clause: 05 §4; 07 §8; GBLD0511
- Input: The same served as `text/plain`, and without `Content-Type`.
- Expected: GBLD0511.

## TC-RESOLVE-011 Scheme and host

- Clause: 05 §4; GBLD0512
- Input: `http://schemas.example.com/o.lode`, `ftp://...`, `file:///etc/passwd` given to the address resolver,
  `https://other.example.com/o.lode`, `https://schemas.example.com@other.example.com/o.lode`.
- Expected: GBLD0512 for each.
- Also: an allow-list entry with a port, path, user, scheme or wildcard throws `ArgumentException`.

## TC-RESOLVE-012 Literal local addresses

- Clause: 05 §4; GBLD0512
- Input: `https://` with `127.0.0.1`, `[::1]`, `10.0.0.1`, `172.16.0.1`, `192.168.0.1`, `169.254.169.254`,
  `[fe80::1]`, `[fd00::1]`, `[::ffff:127.0.0.1]`, `0.0.0.0`, `2130706433`.
- Expected: GBLD0512 for each.
- Also: unlisted addresses of the shared (100.64/10), documentation, benchmarking, multicast and reserved ranges, and
  IPv6 addresses outside global unicast or of 6to4, Teredo, NAT64 or documentation, are GBLD0512.

## TC-RESOLVE-013 Name that resolves to a local address

- Clause: 05 §4; 07 §8; GBLD0512
- Preconditions: The lookup is `HttpSchemaResolverOptions.ResolveHost`.
- Input: An allowed host that the lookup answers with `10.0.0.1`; one that answers a public address first and a loopback
  address at connect time.
- Expected: GBLD0512, checked against the address that is connected.
- Also: a name with one blocked address among several is blocked, and a listed host name does not allow its local
  address unless the address is listed too.

## TC-RESOLVE-014 Loopback over http only when turned on

- Clause: 05 §4
- Input: `http://127.0.0.1/o.lode` with the address listed, first with the option off, then on; `http://10.0.0.1/` on.
- Expected: GBLD0512, loads, GBLD0512.

## TC-RESOLVE-015 Redirects

- Clause: 05 §4; GBLD0512
- Input: A 302 to another host; a 302 to `http` on the same host.
- Expected: GBLD0512 both times, and the target is not requested.
- Also: a redirect has to keep scheme, host and port, at most 4 are followed, and a response reached through a redirect
  is not cached.

## TC-RESOLVE-016 Response size without a length

- Clause: 05 §4; GBLD0514
- Preconditions: `MaxSchemaBytes` is 1024.
- Input: An endless chunked response; a response whose `Content-Length` says 10 and sends 2 MiB.
- Expected: GBLD0514, after at most one read past the limit.

## TC-RESOLVE-017 Resolve time limit

- Clause: 05 §2, §4; GBLD0025
- Preconditions: `ResolveTimeout` is 100 ms.
- Input: A response that never ends.
- Expected: GBLD0025 at the reference.

## TC-RESOLVE-018 Pin

- Clause: 05 §4; 07 §8; GBLD0513
- Input: A reference with the right `sha256:` of the bytes, in upper case hex; then a wrong one; then invalid Lode bytes
  with a wrong pin.
- Expected: Loads; GBLD0513; GBLD0513 and no parse diagnostics.

## TC-RESOLVE-019 Cache

- Clause: 07 §8; GoldBull design: ETag and Cache-Control revalidation
- Input: Two loads with `max-age=60`; two with an `ETag` and `no-cache`; a cached load with a wrong pin.
- Expected: One request; a conditional request answered 304; GBLD0513.
- Also: the cache holds at most 64 entries and 16 MiB, and calls for one URL and size limit share one request.

## TC-RESOLVE-020 Imports of a fetched schema

- Clause: 07 §8; 05 §2; GBLD0410; GBLD0017
- Preconditions: A schema resolver and an import resolver.
- Input: A fetched schema that imports another and has a `%schema` line that names a third; once with `MaxImports` 2 and
  once with `MaxImports` 1.
- Expected: A fetched schema has no import resolver: GBLD0410 with `MaxImports` 2, and GBLD0017 first with 1, as the
  schema itself uses it up. Neither the import nor the third schema is requested.

## TC-RESOLVE-021 Resolver details stay out of client errors

- Clause: 10 §4
- Input: A blocked reference with a path holding `secret-dir`.
- Expected: The diagnostic names the reference as written only, not a resolved local path.
- Also: every diagnostic of a fetched schema keeps its code and position, loses excerpt, path and text, and has the
  reference as its source; limit codes keep their numbers, and a violation of the document still names the constraint.
