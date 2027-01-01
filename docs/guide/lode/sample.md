# Lode: sample

One service configuration, taken from plain data to a schema and then to expressions, followed by the ways to write a
value over several lines. It is non-normative.

## 1. Data

`orders.lode` holds typed values, tags, blocks and comments. It is read in the `data` profile, so nothing is evaluated.
The `%schema` line names the schema of [section 2](#2-schema); a reader only records it.

```lode
%lode 1
%schema "orders.schema.lode#Config"

name: "orders-api"
env: "prod"
replicas: 3
timeout: 30s
started: 2026-12-12T09:00:00Z
build-id: @uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11")
allowed-ips: [@ip("10.0.0.1"), @ip("10.0.0.2")]

listen { host: "0.0.0.0"; port: 8080 }      // the same as listen: { … }

routes: [
  @Get({ path: "/orders"; handler: "List" })
  @Post({ path: "/orders"; handler: "Create" })
]
```

## 2. Schema

`orders.schema.lode` declares the types in the same syntax. A field with `?` is optional, a value after `=` is the
default, and a union of tagged types accepts one of the listed tags. A record is closed: a key that it does not declare
is an error. A [`where` rule](07-schema-and-constraints.md#7-where-rules) relates fields to each other.

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Handler: {
  path: string & =~"^/[a-z0-9/{}-]*$"
  handler: string & len(1..64)
}

type Route: @Get(Handler) | @Post(Handler) | @Delete(Handler)

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  build-id: uuid
  allowed-ips: list<ip> & len(1..32)
  listen: { host: string = "127.0.0.1"; port: int & 1..65535 }
  routes: list<Route> & len(>= 1)
  url?: string
}
where (env != "prod" || replicas >= 2)
where (timeout <= 1min || replicas >= 3)
```

## 3. Constraints

Validation reports every violation, not only the first. This document has two bad fields:

```lode
%lode 1
name: "orders-api"
env: "prod"
replicas: 3
build-id: @uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11")
allowed-ips: [@ip("10.0.0.1")]
listen { host: "0.0.0.0"; port: 70000 }
routes: [@Get({ path: "orders"; handler: "List" })]
```

A validator reports:

```text
orders.lode:7:33   GBLD0502  listen.port: 70000 is outside 1..65535
orders.lode:8:23   GBLD0503  routes[0].path: "orders" does not match ^/[a-z0-9/{}-]*$
```

A `where` rule runs once the fields of its value are valid. So after both are fixed, a document with `env: "prod"` and
`replicas: 1` fails with `GBLD0507`, which names the rule.

## 4. Expressions

`orders.full.lode` derives values instead of writing them out. It uses the `full` profile. A `let` name is usable in
expressions and left out of the result. There are no user functions and no recursion.
[Host functions](06-expressions.md#9-host-functions) such as `host.env` exist only when the program registers them.

```lode
%lode 1
%profile full
%schema "orders.schema.lode#Config"

name: "orders-api"
env: (host.env("DEPLOY_ENV") ?? "dev")
replicas: (env == "prod" ? 3 : 1)
timeout: (30s * (env == "prod" ? 2 : 1))
build-id: @uuid(host.env("BUILD_ID"))
allowed-ips: ([@ip("10.0.0.1")] + extra-ips)

let extra-ips: [@ip("10.0.0.2")]

listen {
  host: "0.0.0.0"
  port: (base-port + replicas)
}
let base-port: 8000

let endpoints: ["orders", "customers", "invoices"]
routes: ([for e in endpoints:
  @Get({ path: t"/${e}"; handler: t"List-${e}" })
])

url: t"http://${listen.host}:${listen.port}/"
```

With `DEPLOY_ENV` set to `prod` and `BUILD_ID` to the UUID above, the result is this plain data, which is what is
validated, serialized or sent over HTTP:

```lode
%lode 1
name: "orders-api"
env: "prod"
replicas: 3
timeout: 1min
build-id: @uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11")
allowed-ips: [@ip("10.0.0.1"), @ip("10.0.0.2")]
listen { host: "0.0.0.0"; port: 8003 }
routes: [
  @Get({ path: "/orders"; handler: "List-orders" })
  @Get({ path: "/customers"; handler: "List-customers" })
  @Get({ path: "/invoices"; handler: "List-invoices" })
]
url: "http://0.0.0.0:8003/"
```

A reader that reads data rejects the same source with `GBLD0301` at the `%profile full` directive. Plain
strings never interpolate, so a `data` document means the same in both profiles.

## 5. Multi-line values

A line ending after a complete value ends the entry. A value continues over lines inside brackets, parentheses or a
multi-line string, or starts on the line after its colon.

### 5.1 Multi-line string

The closing delimiter sets the margin, so the value has no leading or trailing line ending.

```lode
%lode 1
motd: """
    Welcome to orders-api.
      Indented lines keep their extra indent.
    Last line.
    """
description: "one line"
```

### 5.2 Multi-line list

```lode
allowed-ips: [
  @ip("10.0.0.1")
  @ip("10.0.0.2")
  @ip("10.0.0.3"),
]
tags: ["prod", "eu",
       "blue"]
```

### 5.3 Multi-line map or block

```lode
listen {
  host: "0.0.0.0"
  port: 8080;
  tls {
    cert: "/etc/tls/cert.pem"
    key:  "/etc/tls/key.pem"
  }
}
```

### 5.4 Tag with a multi-line payload

```lode
route: @Get({
  path: "/orders"
  handler: "List"
  tags: ["public", "read"]
})
```

### 5.5 Value or brace on the next line

```lode
timeout:
  30s
service "billing"
{
  port: 8080
}
```

### 5.6 Multi-line expression

This needs the full profile. The two `let` entries give the names that the expressions use.

```lode
%profile full

let env: "prod"
let endpoints: ["orders"]
retries: (
  env == "prod"
    ? 5
    : 3
)
routes: ([for e in endpoints:
  @Get({ path: t"/${e}"; handler: t"List-${e}" })
])
```

### 5.7 Entries on one compact line

The `motd`, `allowed-ips` and `listen` entries of the sections above, on one line. A multi-line string is written with
`\n` escapes in the compact form.

```lode
motd:"Welcome to orders-api.\n  Indented lines keep their extra indent.\nLast line.";allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2"),@ip("10.0.0.3")];listen:{host:"0.0.0.0";port:8080;tls:{cert:"/etc/tls/cert.pem";key:"/etc/tls/key.pem"}}
```

### 5.8 A value that does not continue

This is invalid. The first line is a complete entry, so the second starts a new one that is not `key: value`, and a
reader reports `GBLD0201` at line 2, column 3. To add the numbers, write `port: (8080 + 1)` in a document with
`%profile full`.

```text
port: 8080
  + 1
```
