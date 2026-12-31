# Lode: test vectors

The conformance vectors in readable form. Each vector has the same name as its files in the corpus folder,
`docs/dev/lode/corpus/`, whose format is in its `FORMAT.txt`; see also
[specification internals](spec-internals.md#corpus). A result is the compact canonical form of the data. A
diagnostic is written as its code followed by `line:column`. The vectors of
[section 10](#10-vectors-with-a-program-setup) say what the program provides.

## 1. Guide examples

### guide-comments

```lode
/// Where the service listens.
listen {
  host: "0.0.0.0"      // all interfaces
  /- port: 8080
  port: 9090
}
```

Result:

```lode
listen:{host:"0.0.0.0";port:9090}
```

### guide-reserved-words-as-keys

```lode
type: "queue"
where: "eu-west"
let: 3
```

Result:

```lode
type:"queue";where:"eu-west";let:3
```

### guide-raw-string

```lode
pattern: r#"^\d+\s"quoted"$"#
```

Result:

```lode
pattern:"^\\d+\\s\"quoted\"$"
```

### guide-multiline-string

```lode
motd: """
    Hello,
      world
    """
```

Result:

```lode
motd:"Hello,\n  world"
```

### guide-durations

```lode
timeout: 1h30min
poll: 250ms
half: 0.5min
```

Result:

```lode
timeout:1h30min;poll:250ms;half:30s
```

### guide-bytes

```lode
token: b"SGVsbG8="
magic: x"cafe01"
```

Result:

```lode
token:b"SGVsbG8=";magic:b"yv4B"
```

### guide-directives

```lode
%lode 1
%schema "orders.schema.lode#Config"

name: "orders-api"
```

Result:

```lode
name:"orders-api"
```

### guide-line-endings

```lode
timeout:
  30s
service "billing"
{
  port: 8080
}
```

Result:

```lode
timeout:30s;service:{billing:{port:8080}}
```

### guide-value-on-next-line-invalid

```lode
port: 8080
  + 1
```

Diagnostics: `GBLD0201` 2:3

### guide-compact-form

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]
```

Result:

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]
```

### guide-blocks-and-keys

```lode
listen { host: "0.0.0.0"; port: 8080 }
log.level: "info"
"content type": "text/plain"
```

Result:

```lode
listen:{host:"0.0.0.0";port:8080};log:{level:"info"};"content type":"text/plain"
```

### guide-tags-and-lists

```lode
route: @Get({
  path: "/orders"
  handler: "List"
})
allowed-ips: [
  @ip("10.0.0.1")
  @ip("10.0.0.2"),
]
```

Result:

```lode
route:@Get({path:"/orders";handler:"List"});allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2")]
```

### guide-labelled-merge

```lode
service "billing" { port: 8080 }
service "shipping" { port: 8081 }
log.level: "info"
log.file: "a.log"
```

Result:

```lode
service:{billing:{port:8080};shipping:{port:8081}};log:{level:"info";file:"a.log"}
```

### guide-full-profile

Full profile.

```lode
%lode 1
%profile full

let base-port: 8000
type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
  tls?: bool
}
listen { port: (base-port + 3) }
```

Result:

```lode
listen:{port:8003}
```

### guide-tagged-values

```lode
shape: @Circle({ r: 2.5 })
unit: @Empty
```

Result:

```lode
shape:@Circle({r:2.5});unit:@Empty
```

### guide-profile-data

```lode
%profile data

retries: 3
```

Result:

```lode
retries:3
```

### guide-evaluation

Full profile.

```lode
%profile full

let base-port: 8000
replicas: 3
listen {
  host: "0.0.0.0"
  port: (base-port + replicas)
}
url: t"http://${listen.host}:${listen.port}/"
```

Result:

```lode
replicas:3;listen:{host:"0.0.0.0";port:8003};url:"http://0.0.0.0:8003/"
```

### guide-evaluation-result

```lode
replicas: 3
listen: { host: "0.0.0.0"; port: 8003 }
url: "http://0.0.0.0:8003/"
```

Result:

```lode
replicas:3;listen:{host:"0.0.0.0";port:8003};url:"http://0.0.0.0:8003/"
```

### guide-cycle

Full profile.

The guide shows the two entries without the `%profile` line.

```lode
%profile full
let a: (b + 1)
let b: (a + 1)
```

Diagnostics: `GBLD0402` 3:9

### guide-let

Full profile.

```lode
%profile full

let endpoints: ["orders", "customers"]
paths: ([for e in endpoints: t"/${e}"])
```

Result:

```lode
paths:["/orders","/customers"]
```

### guide-spread

Full profile.

```lode
%profile full

let common: { retries: 3 }
let extra: ["eu"]
service { ...common; name: "orders" }
tags: ["prod", ...extra]
```

Result:

```lode
service:{retries:3;name:"orders"};tags:["prod","eu"]
```

### guide-comprehension

Full profile.

```lode
%profile full

let ports: [8000, 8001, 9000]
listeners: ([for p in ports if p < 9000: { port: p }])
```

Result:

```lode
listeners:[{port:8000},{port:8001}]
```

### guide-schema-satisfying-document

```lode
name: "orders-api"
env: "prod"
replicas: 3
listen { port: 8080 }
tags: ["eu"]
```

Result:

```lode
name:"orders-api";env:"prod";replicas:3;listen:{port:8080};tags:["eu"]
```

### guide-schema-directive-path

```lode
%schema "./orders.schema.lode#Config"
name: "orders-api"
```

Result:

```lode
name:"orders-api"
```

### guide-schema-directive-url

```lode
%schema "https://schemas.example.com/orders.schema.lode#Config" sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08
name: "orders-api"
```

Result:

```lode
name:"orders-api"
```

### guide-schema-violating-document

```lode
name: "orders-api"
replicas: 100
listen { port: 70000 }
tags: ["eu"]
```

Result:

```lode
name:"orders-api";replicas:100;listen:{port:70000};tags:["eu"]
```

### guide-data-profile-expression

```lode
name: "api"
retries: (1 + 2)
```

Diagnostics: `GBLD0301` 2:10

### guide-http-body

The body of the request in the HTTP chapter.

```lode
name:"wheel";shape:@Circle({r:2.5})
```

Result:

```lode
name:"wheel";shape:@Circle({r:2.5})
```

### guide-binding-document

```lode
name: "wheel"
shape: @Circle({ r: 2.5 })
```

Result:

```lode
name:"wheel";shape:@Circle({r:2.5})
```

### guide-registry-file

```lode
%lode 1

"Contoso.Shapes.Shape" {
  default: "Circle"
  tags {
    "Circle" {
      type: "Contoso.Shapes.Circle"
      payload: "record"
      aliases: [
        "Disc"
      ]
    }
    "Rect" {
      type: "Contoso.Shapes.Rect"
      payload: "record"
    }
  }
}
```

Result:

```lode
"Contoso.Shapes.Shape":{default:"Circle";tags:{Circle:{type:"Contoso.Shapes.Circle";payload:"record";aliases:["Disc"]};Rect:{type:"Contoso.Shapes.Rect";payload:"record"}}}
```

### guide-standard-tags

```lode
timeout: @duration("90min")                              // 1h30min
started: @datetime("2026-12-12T09:30:00.500+00:00")      // 2026-12-12T09:30:00.5Z
day: @date("2026-12-12")                                 // 2026-12-12
opens: @time("09:30:00.000")                             // 09:30:00
price: @decimal("1E+3")                                  // 1e3
count: @decimal("1")                                     // @decimal("1")
id: @uuid("6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11")        // @uuid("6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11")
host: @ip("2001:DB8:0:0:0:0:0:1")                        // @ip("2001:db8::1")
home: @uri("https://example.com/a")                      // @uri("https://example.com/a")
mask: @hex("0A")                                         // b"Cg=="
token: @b64("Cg==")                                      // b"Cg=="
ratio: @f64("inf")                                       // @f64("inf")
```

Result:

```lode
timeout:1h30min;started:2026-12-12T09:30:00.5Z;day:2026-12-12;opens:09:30:00;price:1e3;count:@decimal("1");id:@uuid("6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11");host:@ip("2001:db8::1");home:@uri("https://example.com/a");mask:b"Cg==";token:b"Cg==";ratio:@f64("inf")
```

### guide-user-tags

```lode
shape: @Circle({ r: 2.5 })
order: @OrderId("A-17")
cache: @Off
```

Result:

```lode
shape:@Circle({r:2.5});order:@OrderId("A-17");cache:@Off
```

### guide-default-type

```lode
first: @Circle({ r: 2.5 });
second: { r: 2.5 };
```

Result:

```lode
first:@Circle({r:2.5});second:{r:2.5}
```

### guide-stable-mode

```lode
first:@Circle({r:2.5});second:@Rect({w:2.5;h:3.5})
```

Result:

```lode
first:@Circle({r:2.5});second:@Rect({w:2.5;h:3.5})
```

### guide-minimal-mode

```lode
first:{r:2.5};second:@Rect({w:2.5;h:3.5})
```

Result:

```lode
first:{r:2.5};second:@Rect({w:2.5;h:3.5})
```

### guide-schema-document

Full profile.

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
}

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  listen: Listen
  tags: list<string & =~"^[a-z-]+$">
}
where (env != "prod" || replicas >= 2)
```

Result:

```lode
{}
```

### guide-schema-unions

Full profile.

```lode
type Handler: {
  path: string & =~"^/"
  handler: string & len(1..64)
}
type Route: @Get(Handler) | @Post(Handler)
type Routes: list<Route> & len(>= 1)
```

Result:

```lode
{}
```

### guide-schema-where

Full profile.

```lode
type Port: int
where (value % 2 == 0)

type Scale: {
  replicas: int
  env: string
}
where (env != "prod" || replicas >= 2)
where (replicas <= 50)
```

Result:

```lode
{}
```

### guide-converted-json

```lode
name: "api"
ratio: 19.90
port: 8080
tags: ["a", null]
```

Result:

```lode
name:"api";ratio:19.90;port:8080;tags:["a",null]
```

### guide-canonical-compact

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"];shape:@Circle({r:2.5});off:@Off
```

Result:

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"];shape:@Circle({r:2.5});off:@Off
```

### guide-canonical-pretty

```lode
name: "api"
listen: {
  host: "0.0.0.0"
  port: 8080
}
tags: [
  "a"
  "b"
]
shape: @Circle({
  r: 2.5
})
off: @Off
```

Result:

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"];shape:@Circle({r:2.5});off:@Off
```

### guide-newer-minor

```lode
%lode 1.1
name: "api"
```

Diagnostics: `GBLD0225` 1:7

### guide-sample-data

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

Result:

```lode
name:"orders-api";env:"prod";replicas:3;timeout:30s;started:2026-12-12T09:00:00Z;build-id:@uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11");allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2")];listen:{host:"0.0.0.0";port:8080};routes:[@Get({path:"/orders";handler:"List"}),@Post({path:"/orders";handler:"Create"})]
```

### guide-sample-schema

Full profile.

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

Result:

```lode
{}
```

### guide-sample-full-result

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

Result:

```lode
name:"orders-api";env:"prod";replicas:3;timeout:1min;build-id:@uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11");allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2")];listen:{host:"0.0.0.0";port:8003};routes:[@Get({path:"/orders";handler:"List-orders"}),@Get({path:"/customers";handler:"List-customers"}),@Get({path:"/invoices";handler:"List-invoices"})];url:"http://0.0.0.0:8003/"
```

## 2. Lexical

### lex-crlf-line-endings

Shown with escapes; the file holds the bytes themselves.

```text
a: 1\r
b: 2\r
```

Result:

```lode
a:1;b:2
```

### lex-no-final-line-ending

```lode
a: 1
```

Result:

```lode
a:1
```

### lex-empty-document

(empty input)

Result:

```lode
{}
```

### lex-comment-forms

```lode
/* a /* b */ c */ a: 1 // end
/// doc
b: 2
//// x
```

Result:

```lode
a:1;b:2
```

### lex-slashdash

```lode
a: 1
/- b: 2
c {
  /- p: 1
  q: 2
}
```

Result:

```lode
a:1;c:{q:2}
```

### lex-escapes

```lode
a: "q\" b\\ s\/ n\n t\t \u00e9 \u{1F600} \uD834\uDD1E"
```

Result:

```lode
a:"q\" b\\ s/ n\n t\t é 😀 𝄞"
```

### lex-raw-strings

```lode
a: r#"a"b"#
b: r##"a"#b"##
```

Result:

```lode
a:"a\"b";b:"a\"#b"
```

### lex-raw-string-crlf

Shown with escapes; the file holds the bytes themselves.

```text
a: r#"x\r
y"#\r
```

Result:

```lode
a:"x\ny"
```

### lex-multiline-crlf

Shown with escapes; the file holds the bytes themselves.

```text
a: """\r
  x\r
  y\r
  """\r
```

Result:

```lode
a:"x\ny"
```

### lex-multiline-empty

```lode
a: """
"""
```

Result:

```lode
a:""
```

### lex-multiline-blank-line

```lode
a: """
  a

  b ""
  """; n: 1
```

Result:

```lode
a:"a\n\nb \"\"";n:1
```

### lex-identifiers

```lode
_-: 1
a-b: 2
build-id: 3
true: 4
null: 5
```

Result:

```lode
_-:1;a-b:2;build-id:3;true:4;null:5
```

### lex-integers

```lode
a: 1_000
b: 0xFF
c: 0b1010
d: +5
e: -0
f: -12
g: 123456789012345678901234567890
```

Result:

```lode
a:1000;b:255;c:10;d:5;e:0;f:-12;g:123456789012345678901234567890
```

### lex-numbers

```lode
a: 19.90
b: 6.02E+23
c: +1.50
d: -2.5e-3
```

Result:

```lode
a:19.90;b:6.02e23;c:1.50;d:-2.5e-3
```

### lex-exponents

```lode
a: 1e03
b: 2E+007
c: 5e-00
```

Result:

```lode
a:1e3;b:2e7;c:5e0
```

### lex-durations

```lode
a: 90min
b: -1.5h
c: 0s
d: 0.5ms
e: 25h
```

Result:

```lode
a:1h30min;b:-1h30min;c:0s;d:0.5ms;e:1d1h
```

### lex-date-and-time

```lode
a: 2026-12-12
b: 09:30:00.500
c: 2026-12-12T09:30:00+00:00
d: 2026-12-12T09:30:00.5-00:00
e: 2026-12-12T09:30:00+05:30
```

Result:

```lode
a:2026-12-12;b:09:30:00.5;c:2026-12-12T09:30:00Z;d:2026-12-12T09:30:00.5Z;e:2026-12-12T09:30:00+05:30
```

### lex-glued-prefixes

```lode
b "x" { }
t "a" {}
r "a" {}
c: x"0a"
```

Result:

```lode
b:{x:{}};t:{a:{}};r:{a:{}};c:b"Cg=="
```

### lex-divide-by-negative

Full profile.

```lode
a: (10 / -2)
```

Result:

```lode
a:-5
```

### lex-slashdash-in-expression

Full profile.

```lode
a: (10/-2)
```

Diagnostics: `GBLD0201` 1:7

## 3. Grammar

### gram-root-scalar

```lode
42
```

Result:

```lode
42
```

### gram-root-list

```lode
[1, 2]
```

Result:

```lode
[1,2]
```

### gram-root-empty-map

```lode
{}
```

Result:

```lode
{}
```

### gram-root-tag

```lode
@a(1)
```

Result:

```lode
@a(1)
```

### gram-semicolons

```lode
a: 1;
b: 2; c: 3
;
d: 4;
```

Result:

```lode
a:1;b:2;c:3;d:4
```

### gram-spanning-comment-separates

```lode
a: 1 /*
*/ b: 2
```

Result:

```lode
a:1;b:2
```

### gram-colon-on-next-line

```lode
a
: 1
b: // c
 2
```

Result:

```lode
a:1;b:2
```

### gram-brace-on-next-line

```lode
a
"l"
{
}
```

Result:

```lode
a:{l:{}}
```

### gram-list-separators

```lode
a: [
1
2,
3,
]
b: []
c: [ ]
```

Result:

```lode
a:[1,2,3];b:[];c:[]
```

### gram-nested

```lode
a: [{b: [{}]}, {c: 1; d: {}}]
```

Result:

```lode
a:[{b:[{}]},{c:1;d:{}}]
```

### gram-dotted-and-quoted-keys

```lode
a.b: 1
"a.b": 2
a."c d".e: 3
```

Result:

```lode
a:{b:1;"c d":{e:3}};"a.b":2
```

### gram-labels

```lode
k "a" "b" { c: 1 }
```

Result:

```lode
k:{a:{b:{c:1}}}
```

### gram-directives

```lode
%lode 1
%profile data
%schema "s#T"

a: 1
```

Result:

```lode
a:1
```

### gram-version-1-0

```lode
%lode 1.0
a: 1
```

Result:

```lode
a:1
```

### gram-keyword-keys

```lode
import: 1; as: 2; for: 3; in: 4; if: 5
let "a" {}
```

Result:

```lode
import:1;as:2;for:3;in:4;if:5;let:{a:{}}
```

### gram-import-without-space

Full profile.

```lode
import"a" as b
```

Diagnostics: `GBLD0201` 1:7

### gram-schema-without-space

```lode
%schema"a"
```

Diagnostics: `GBLD0224` 1:8

### gram-schema-pin-without-space

```lode
%schema "a"sha256:0000000000000000000000000000000000000000000000000000000000000000
```

Diagnostics: `GBLD0224` 1:12

### gram-dotted-reference-root

Full profile.

```lode
a.b
```

Diagnostics: `GBLD0401` 1:1

### gram-remainder-without-spaces

Full profile.

```lode
let a: 7
let b: 3
v: (a%b)
```

Result:

```lode
v:1
```

### gram-removed-type-entry

Full profile.

```lode
/-type int: 3
v: 1
```

Result:

```lode
v:1
```

### gram-call-on-root

Full profile.

```lode
a: ($())
```

Diagnostics: `GBLD0201` 1:6

## 4. Multi-line values

### multi-string

```lode
%lode 1
motd: """
    Welcome to orders-api.
      Indented lines keep their extra indent.
    Last line.
    """
description: "one line"
```

Result:

```lode
motd:"Welcome to orders-api.\n  Indented lines keep their extra indent.\nLast line.";description:"one line"
```

### multi-list

```lode
allowed-ips: [
  @ip("10.0.0.1")
  @ip("10.0.0.2")
  @ip("10.0.0.3"),
]
tags: ["prod", "eu",
       "blue"]
```

Result:

```lode
allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2"),@ip("10.0.0.3")];tags:["prod","eu","blue"]
```

### multi-block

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

Result:

```lode
listen:{host:"0.0.0.0";port:8080;tls:{cert:"/etc/tls/cert.pem";key:"/etc/tls/key.pem"}}
```

### multi-tag-payload

```lode
route: @Get({
  path: "/orders"
  handler: "List"
  tags: ["public", "read"]
})
```

Result:

```lode
route:@Get({path:"/orders";handler:"List";tags:["public","read"]})
```

### multi-next-line

```lode
timeout:
  30s
service "billing"
{
  port: 8080
}
```

Result:

```lode
timeout:30s;service:{billing:{port:8080}}
```

### multi-expression

Full profile.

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

Result:

```lode
retries:5;routes:[@Get({path:"/orders";handler:"List-orders"})]
```

### multi-compact-line

```lode
motd:"Welcome to orders-api.\n  Indented lines keep their extra indent.\nLast line.";allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2"),@ip("10.0.0.3")];listen:{host:"0.0.0.0";port:8080;tls:{cert:"/etc/tls/cert.pem";key:"/etc/tls/key.pem"}}
```

Result:

```lode
motd:"Welcome to orders-api.\n  Indented lines keep their extra indent.\nLast line.";allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2"),@ip("10.0.0.3")];listen:{host:"0.0.0.0";port:8080;tls:{cert:"/etc/tls/cert.pem";key:"/etc/tls/key.pem"}}
```

### multi-continuation-invalid

```lode
port: 8080
  + 1
```

Diagnostics: `GBLD0201` 2:3

## 5. Data model and tags

### data-value-kinds-differ

```lode
a: 1
b: 1.0
c: "1"
d: 19.9
```

Result:

```lode
a:1;b:1.0;c:"1";d:19.9
```

### data-standard-tag-forms

```lode
a: @b64("Cg==")
b: x"0a"
c: @hex("0a")
d: @duration("0.5min")
e: @decimal("19.90")
f: @datetime("2026-12-12T09:30:00-00:00")
```

Result:

```lode
a:b"Cg==";b:b"Cg==";c:b"Cg==";d:30s;e:19.90;f:2026-12-12T09:30:00Z
```

### data-decimal-keeps-kind

```lode
a: @decimal("-3")
b: @decimal("1.0")
```

Result:

```lode
a:@decimal("-3");b:1.0
```

### data-floats

```lode
a: @f64("nan")
b: @f64("-inf")
```

Result:

```lode
a:@f64("nan");b:@f64("-inf")
```

### data-tags-without-payload

```lode
a: @e
b: @e()
c: @e(null)
d: @acme.shapes.Circle({})
```

Result:

```lode
a:@e;b:@e;c:@e(null);d:@acme.shapes.Circle({})
```

### data-tag-names-case

```lode
a: @DateTime("x")
```

Result:

```lode
a:@DateTime("x")
```

### data-nested-tags

```lode
a: @a(@b(1))
b: [@a
@b]
```

Result:

```lode
a:@a(@b(1));b:[@a,@b]
```

## 6. Versions and lint

### version-lenient

Options `lenient` = `true`.

```lode
%lode 1.9
a: 1
```

Result:

```lode
a:1
```

Diagnostics: `GBLD0602` 1:7

### lint-bidi-comment

Shown with escapes; the file holds the bytes themselves.

```text
a: 1 // \u202E
```

Result:

```lode
a:1
```

Diagnostics: `GBLD0601` 1:9

### lint-bidi-string

Shown with escapes; the file holds the bytes themselves.

```text
a: "\u200F"
```

Result:

```lode
a:"\u200f"
```

Diagnostics: `GBLD0601` 1:5

### lint-diagnostics-limit

Options `MaxDiagnostics` = `1`.

Shown with escapes; the file holds the bytes themselves.

```text
a: 1 // \u200E\u200F
```

Result:

```lode
a:1
```

Diagnostics: `GBLD0601` 1:9, `GBLD0024` 0:0

## 7. JSON to Lode

The documents are typed from the examples of RFC 8259 and from the constraints of RFC 7493.

### json-image-object

```json
{
  "Image": {
    "Width": 800,
    "Height": 600,
    "Title": "View from 15th Floor",
    "Thumbnail": {"Url": "http://www.example.com/image/481989943", "Height": 125, "Width": 100},
    "Animated": false,
    "IDs": [116, 943, 234, 38793]
  }
}
```

Result:

```lode
Image:{Width:800;Height:600;Title:"View from 15th Floor";Thumbnail:{Url:"http://www.example.com/image/481989943";Height:125;Width:100};Animated:false;IDs:[116,943,234,38793]}
```

### json-location-array

```json
[{"precision": "zip", "Latitude": 37.7668, "Longitude": -122.3959, "Country": "US"}]
```

Result:

```lode
[{precision:"zip";Latitude:37.7668;Longitude:-122.3959;Country:"US"}]
```

### json-root-string

```json
"Hello world!"
```

Result:

```lode
"Hello world!"
```

### json-root-number

```json
42
```

Result:

```lode
42
```

### json-root-true

```json
true
```

Result:

```lode
true
```

### json-empty-object

```json
{}
```

Result:

```lode
{}
```

### json-numbers

```json
[-0, -0.0, 1E+3, 2.50, 12345678901234567890]
```

Result:

```lode
[0,-0.0,1e3,2.50,12345678901234567890]
```

### json-strings

```json
{"a b": "\u00e9 \uD834\uDD1E \/", "": null}
```

Result:

```lode
"a b":"é 𝄞 /";"":null
```

### json-invalid-utf8

Shown with escapes; the file holds the bytes themselves.

```text
"\xff"
```

Diagnostics: `GBLD0001` 1:2

### json-byte-order-mark

Shown with escapes; the file holds the bytes themselves.

```text
\uFEFF1
```

Diagnostics: `GBLD0002` 1:1

### json-noncharacter

Shown with escapes; the file holds the bytes themselves.

```text
"\uFDD0"
```

Diagnostics: `GBLD0003` 1:2

### json-unpaired-surrogate

```json
"\uD800"
```

Diagnostics: `GBLD0105` 1:2

### json-duplicate-name

```json
{"a": 1, "a": 2}
```

Diagnostics: `GBLD0302` 1:10

### json-trailing-comma

```json
[1, 2,]
```

Diagnostics: `GBLD0309` 1:7

### json-comment

```json
{"a": 1} // no
```

Diagnostics: `GBLD0309` 1:10

## 8. Lode to JSON

### tojson-typed-values

```lode
a: null
b: 19.90
c: @f64("inf")
d: b"Cg=="
e: 2026-12-12T09:30:00Z
f: 2026-12-12
g: 09:30:00.5
h: 1h30min
i: @uuid("6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11")
j: @ip("10.0.0.1")
k: @uri("https://example.com/a")
l: [true, {}]
```

Result:

```json
{"a":null,"b":19.90,"c":"Infinity","d":"Cg==","e":"2026-12-12T09:30:00+00:00","f":"2026-12-12","g":"09:30:00.5","h":"01:30:00","i":"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11","j":"10.0.0.1","k":"https://example.com/a","l":[true,{}]}
```

### tojson-durations

```lode
a: -1.5ms
b: 25h
c: 0s
```

Result:

```json
{"a":"-00:00:00.0015000","b":"1.01:00:00","c":"00:00:00"}
```

## 9. Diagnostics

### gbld0001-invalid-utf8

Shown with escapes; the file holds the bytes themselves.

```text
a: "\xff"
```

Diagnostics: `GBLD0001` 1:5

### gbld0002-byte-order-mark

Shown with escapes; the file holds the bytes themselves.

```text
\uFEFFa: 1
```

Diagnostics: `GBLD0002` 1:1

### gbld0003-noncharacter

Shown with escapes; the file holds the bytes themselves.

```text
a: "\uFDD0"
```

Diagnostics: `GBLD0003` 1:5

### gbld0004-control-character

Shown with escapes; the file holds the bytes themselves.

```text
a: 1 // \u0001
```

Diagnostics: `GBLD0004` 1:9

### gbld0005-lone-carriage-return

Shown with escapes; the file holds the bytes themselves.

```text
a: 1\rb: 2
```

Diagnostics: `GBLD0005` 1:5

### gbld0010-document-size

Options `MaxDocumentBytes` = `4`.

```lode
a: 1
b: 2
```

Diagnostics: `GBLD0010` 0:0

### gbld0011-depth

Options `MaxDepth` = `2`.

```lode
a: [[1]]
```

Diagnostics: `GBLD0011` 1:5

### gbld0012-values

Options `MaxNodes` = `3`.

```lode
[1, 2, 3]
```

Diagnostics: `GBLD0012` 1:8

### gbld0013-string-bytes

Options `MaxStringBytes` = `3`.

```lode
a: "abcd"
```

Diagnostics: `GBLD0013` 1:4

### gbld0014-key-bytes

Options `MaxKeyBytes` = `3`.

```lode
abcd: 1
```

Diagnostics: `GBLD0014` 1:1

### gbld0015-number-characters

Options `MaxNumberChars` = `3`.

```lode
a: 12345
```

Diagnostics: `GBLD0015` 1:4

### gbld0020-operators

Full profile; options `MaxExpressionOperators` = `1`.

```lode
a: (1 + 2 + 3)
```

Diagnostics: `GBLD0020` 1:11

### gbld0021-computed-bytes

Full profile; options `MaxComputedBytes` = `1`.

```lode
a: ("ab" + "cd")
```

Diagnostics: `GBLD0021` 1:10

### gbld0022-pattern-bytes

Full profile; options `MaxPatternBytes` = `2`.

```lode
a: ("a" =~ "abc")
```

Diagnostics: `GBLD0022` 1:12

### gbld0026-pattern-size

Full profile; options `MaxPatternSize` = `3`.

```lode
a: ("a" =~ "a{5}")
```

Diagnostics: `GBLD0026` 1:12

### gbld0027-patterns

Full profile; options `MaxPatterns` = `1`.

```lode
a: ("a" =~ "a")
b: ("a" =~ "b")
```

Diagnostics: `GBLD0027` 2:12

### gbld0101-unexpected-character

```lode
a: ^
```

Diagnostics: `GBLD0101` 1:4

### gbld0102-unterminated-string

```lode
a: "abc
```

Diagnostics: `GBLD0102` 1:4

### gbld0103-tab-in-string

Shown with escapes; the file holds the bytes themselves.

```text
a: "x\ty"
```

Diagnostics: `GBLD0103` 1:6

### gbld0104-invalid-escape

```lode
a: "\q"
```

Diagnostics: `GBLD0104` 1:5

### gbld0104-escape-above-range

```lode
a: "\u{110000}"
```

Diagnostics: `GBLD0104` 1:5

### gbld0105-unpaired-surrogate

```lode
a: "\uD800"
```

Diagnostics: `GBLD0105` 1:5

### gbld0106-unterminated-raw-string

```lode
a: r#"abc
```

Diagnostics: `GBLD0106` 1:4

### gbld0107-unterminated-comment

```lode
a: 1 /* x
```

Diagnostics: `GBLD0107` 1:6

### gbld0108-text-after-opening

```lode
a: """ x
  """
```

Diagnostics: `GBLD0108` 1:7

### gbld0109-margin

```lode
a: """
  x
 y
  """
```

Diagnostics: `GBLD0109` 3:1

### gbld0110-unterminated-multiline

```lode
a: """
  x
```

Diagnostics: `GBLD0110` 1:4

### gbld0111-quotes-after-text

```lode
a: """
  x"""
```

Diagnostics: `GBLD0111` 2:4

### gbld0112-number-then-letter

```lode
a: 1abc
```

Diagnostics: `GBLD0112` 1:4

### gbld0112-leading-zero

```lode
a: 01
```

Diagnostics: `GBLD0112` 1:4

### gbld0113-duration-unit

```lode
a: 1m
```

Diagnostics: `GBLD0113` 1:4

### gbld0113-duration-unit-order

```lode
a: 1s1h
```

Diagnostics: `GBLD0113` 1:4

### gbld0114-duration-ticks

```lode
a: 0.00000001s
```

Diagnostics: `GBLD0114` 1:4

### gbld0115-timestamp-without-offset

```lode
a: 2026-12-12T09:30:00
```

Diagnostics: `GBLD0115` 1:4

### gbld0116-no-such-date

```lode
a: 2026-02-30
```

Diagnostics: `GBLD0116` 1:4

### gbld0117-base64

```lode
a: b"abc"
```

Diagnostics: `GBLD0117` 1:4

### gbld0118-hex

```lode
a: x"abc"
```

Diagnostics: `GBLD0118` 1:4

### gbld0201-unexpected-token

```lode
a: }
```

Diagnostics: `GBLD0201` 1:4

### gbld0202-end-of-input

```lode
a: {b: 1
```

Diagnostics: `GBLD0202` 1:9

### gbld0203-missing-separator

```lode
a: 1 b: 2
```

Diagnostics: `GBLD0203` 1:6

### gbld0204-two-semicolons

```lode
a: 1;;b: 2
```

Diagnostics: `GBLD0204` 1:6

### gbld0204-empty-list-element

```lode
[1,,2]
```

Diagnostics: `GBLD0204` 1:4

### gbld0205-space-before-dot

```lode
a . b: 1
```

Diagnostics: `GBLD0205` 1:2

### gbld0206-raw-key

```lode
r#"k"#: 1
```

Diagnostics: `GBLD0206` 1:1

### gbld0207-two-payloads

```lode
a: @t(1,2)
```

Diagnostics: `GBLD0207` 1:8

### gbld0208-binary-minus

Full profile.

```lode
let x: 3
a: (x -1)
```

Diagnostics: `GBLD0208` 2:7

### gbld0220-unknown-directive

```lode
%foo 1
```

Diagnostics: `GBLD0220` 1:1

### gbld0221-directive-twice

```lode
%lode 1
%lode 1
```

Diagnostics: `GBLD0221` 2:1

### gbld0222-directive-after-entry

```lode
a: 1
%profile data
```

Diagnostics: `GBLD0222` 2:1

### gbld0223-version-not-first

```lode
%profile data
%lode 1
```

Diagnostics: `GBLD0223` 2:1

### gbld0224-profile-argument

```lode
%profile fancy
```

Diagnostics: `GBLD0224` 1:10

### gbld0224-version-leading-zero

```lode
%lode 01
```

Diagnostics: `GBLD0224` 1:7

### gbld0225-newer-minor

```lode
%lode 1.9
a: 1
```

Diagnostics: `GBLD0225` 1:7

### gbld0226-other-major

```lode
%lode 2
```

Diagnostics: `GBLD0226` 1:7

### gbld0301-expression-in-data

```lode
a: (1)
```

Diagnostics: `GBLD0301` 1:4

### gbld0301-full-directive-in-data

```lode
%profile full
a: 1
```

Diagnostics: `GBLD0301` 1:1

### gbld0302-duplicate-key

```lode
name: 1
name: 2
```

Diagnostics: `GBLD0302` 2:1

### gbld0302-block-twice

```lode
service "a" {}
service "a" {}
```

Diagnostics: `GBLD0302` 2:1

### gbld0303-argument-kind

```lode
a: @uuid(1)
```

Diagnostics: `GBLD0303` 1:4

### gbld0304-argument-format

```lode
a: @ip("x")
```

Diagnostics: `GBLD0304` 1:8

### gbld0401-unknown-name

Full profile.

```lode
a: (nosuch)
```

Diagnostics: `GBLD0401` 1:5

### gbld0401-in-skipped-branch

Full profile.

```lode
a: (false ? nosuch : 1)
```

Diagnostics: `GBLD0401` 1:13

### gbld0402-cycle

Full profile.

```lode
let a: (b)
let b: (a)
```

Diagnostics: `GBLD0402` 2:9

### gbld0403-operator-kinds

Full profile.

```lode
a: (1 + "a")
```

Diagnostics: `GBLD0403` 1:7

### gbld0404-unknown-function

Full profile.

```lode
a: (nosuch(1))
```

Diagnostics: `GBLD0404` 1:5

### gbld0405-host-function

Full profile.

```lode
a: (host.env("X"))
```

Diagnostics: `GBLD0405` 1:5

### gbld0406-arguments

Full profile.

```lode
a: (len(1))
```

Diagnostics: `GBLD0406` 1:5

### gbld0407-division-by-zero

Full profile.

```lode
a: (1 / 0)
```

Diagnostics: `GBLD0407` 1:7

### gbld0408-no-element

Full profile.

```lode
let l: [1]
a: (l[5])
```

Diagnostics: `GBLD0408` 2:6

### gbld0409-spread-kind

Full profile.

```lode
let m: {k: 1}
a: [...m]
```

Diagnostics: `GBLD0409` 2:5

### gbld0410-no-resolver

Full profile.

```lode
import "./x.lode" as x
```

Diagnostics: `GBLD0410` 1:8

### gbld0412-invalid-pattern

Full profile.

```lode
a: ("a" =~ "(")
```

Diagnostics: `GBLD0412` 1:12

### gbld0414-declared-twice

Full profile.

```lode
let a: 1
let a: 2
```

Diagnostics: `GBLD0414` 2:5

## 10. Vectors with a program setup

### guide-interpolated-reference

Full profile.

Setup: the document also has the `listen` map that the string reads.

```lode
listen { host: "example.com"; port: 443 }
url: t"https://${listen.host}:${listen.port}/"
```

Result:

```lode
listen:{host:"example.com";port:443};url:"https://example.com:443/"
```

### guide-host-function

Full profile.

Setup: the program registers `host.env`, which returns `"prod"` for `DEPLOY_ENV`.

```lode
%profile full

env: (host.env("DEPLOY_ENV") ?? "dev")
replicas: (env == "prod" ? 3 : 1)
```

Result:

```lode
env:"prod";replicas:3
```

### guide-import

Full profile.

Setup: an import resolver gives `./defaults.lode` with the content shown.

Content of `./defaults.lode`:

```lode
retries: 3
```

```lode
%profile full

import "./defaults.lode" as defaults
service { ...defaults; name: "orders" }
```

Result:

```lode
service:{retries:3;name:"orders"}
```

### guide-schema-defaults

Setup: validate the document against type `Config` of the schema.

Schema:

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
}

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  listen: Listen
  tags: list<string & =~"^[a-z-]+$">
}
where (env != "prod" || replicas >= 2)
```

```lode
name: "orders-api"
env: "prod"
replicas: 3
listen { port: 8080 }
tags: ["eu"]
```

Result:

```lode
name:"orders-api";env:"prod";replicas:3;listen:{port:8080;host:"127.0.0.1"};tags:["eu"];timeout:30s
```

### guide-schema-violations

Setup: validate the document against type `Config` of the schema.

Schema:

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
}

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  listen: Listen
  tags: list<string & =~"^[a-z-]+$">
}
where (env != "prod" || replicas >= 2)
```

```lode
name: "orders-api"
replicas: 100
listen { port: 70000 }
tags: ["eu"]
```

Diagnostics: `GBLD0502` 2:11, `GBLD0502` 3:16

### guide-schema-sample-violations

Setup: validate the document against type `Config` of the schema.

Schema:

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

Diagnostics: `GBLD0502` 7:33, `GBLD0503` 8:23

### guide-sample-full

Full profile.

Setup: the program registers `host.env`, which returns `"prod"` for `DEPLOY_ENV` and the identifier of the data example for `BUILD_ID`.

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

Result:

```lode
name:"orders-api";env:"prod";replicas:3;timeout:1min;build-id:@uuid("3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11");allowed-ips:[@ip("10.0.0.1"),@ip("10.0.0.2")];listen:{host:"0.0.0.0";port:8003};routes:[@Get({path:"/orders";handler:"List-orders"}),@Get({path:"/customers";handler:"List-customers"}),@Get({path:"/invoices";handler:"List-invoices"})];url:"http://0.0.0.0:8003/"
```

### gram-import-comments

Full profile.

Setup: an import resolver gives `a` with the content shown.

Content of `a`:

```lode
x: 1
```

```lode
import/*c*/"a"/*c*/as b
```

Result:

```lode
{}
```

### gbld0016-steps

Full profile; options `MaxExpressionSteps` = `1`.

Setup: none.

```lode
a: (1 + 1 + 1)
```

Diagnostics: `GBLD0016` 1:4

### gbld0017-imports

Full profile; options `MaxImports` = `1`.

Setup: an import resolver gives `a.lode` and `b.lode`.

Content of `a.lode`:

```lode
x: 1
```

```lode
import "a.lode" as a
import "b.lode" as b
```

Diagnostics: `GBLD0017` 2:1

### gbld0018-import-depth

Full profile; options `MaxImportDepth` = `1`.

Setup: an import resolver gives `a.lode` and `b.lode`.

The diagnostic points into `a.lode`, which its `Source` names.

Content of `a.lode`:

```lode
import "b.lode" as b
```

```lode
import "a.lode" as a
```

Diagnostics: `GBLD0018` 1:1

### gbld0019-total-bytes

Full profile; options `MaxTotalBytes` = `30`.

Setup: an import resolver gives `a.lode`.

Content of `a.lode`:

```lode
x: "0123456789"
```

```lode
import "a.lode" as a
```

Diagnostics: `GBLD0019` 1:1

### gbld0023-validation-steps

Options `MaxValidationSteps` = `1`.

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: list<int>
```

```lode
[1, 2, 3]
```

Diagnostics: `GBLD0023` 1:2

### gbld0025-resolve-time

Full profile; options `ResolveTimeout` = `"00:00:00.001"`.

Setup: an import resolver that does not answer before `ResolveTimeout`.

```lode
import "a.lode" as a
```

Diagnostics: `GBLD0025` 1:8

### gbld0028-evaluation-depth

Full profile; options `MaxEvaluationDepth` = `1`.

Setup: none.

```lode
a: (1 + 1)
```

Diagnostics: `GBLD0028` 1:5

### gbld0029-host-time

Full profile; options `HostTimeout` = `"00:00:00.001"`.

Setup: a host function `host.wait` that does not return before `HostTimeout`.

```lode
a: (host.wait())
```

Diagnostics: `GBLD0029` 1:5

### gbld0411-import-cycle

Full profile.

Setup: an import resolver gives `a.lode`, which imports itself.

The diagnostic points into `a.lode`, which its `Source` names.

Content of `a.lode`:

```lode
import "a.lode" as a
```

```lode
import "a.lode" as a
```

Diagnostics: `GBLD0411` 1:8

### gbld0413-import-blocked

Full profile.

Setup: an import resolver whose allow-list is empty.

```lode
import "a.lode" as a
```

Diagnostics: `GBLD0413` 1:8

### gbld0415-host-failure

Full profile.

Setup: a host function `host.fail` that throws.

```lode
a: (host.fail())
```

Diagnostics: `GBLD0415` 1:5

### gbld0305-unknown-tag

Options `rejectUnknownTags` = `true`.

Setup: no registry, with the option that rejects unknown tags.

```lode
a: @nope
```

Diagnostics: `GBLD0305` 1:4

### gbld0306-unregistered-tag

Setup: bind to type `Shape`, whose registry holds `Circle` with the member `r` and `Rect` with the members `w` and `h`, without a default.

```lode
@Triangle({ a: 1 })
```

Diagnostics: `GBLD0306` 1:1

### gbld0307-missing-tag

Setup: bind to type `Shape`, whose registry holds `Circle` with the member `r` and `Rect` with the members `w` and `h`, without a default.

```lode
{ r: 2.5 }
```

Diagnostics: `GBLD0307` 1:1

### gbld0308-payload

Setup: bind to type `Shape`, whose registry holds `Circle` with the member `r` and `Rect` with the members `w` and `h`, without a default.

```lode
@Circle(2.5)
```

Diagnostics: `GBLD0308` 1:9

### gbld0501-kind

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: int }
```

```lode
a: "3"
```

Diagnostics: `GBLD0501` 1:4

### gbld0502-range

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: int & 1..5 }
```

```lode
a: 9
```

Diagnostics: `GBLD0502` 1:4

### gbld0503-pattern

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: string & =~"^x" }
```

```lode
a: "y"
```

Diagnostics: `GBLD0503` 1:4

### gbld0504-length

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: string & len(1..2) }
```

```lode
a: "abc"
```

Diagnostics: `GBLD0504` 1:4

### gbld0505-required

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { m: { a: int } }
```

```lode
m: {}
```

Diagnostics: `GBLD0505` 1:4

### gbld0506-unknown-field

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: int }
```

```lode
a: 1
b: 2
```

Diagnostics: `GBLD0506` 2:1

### gbld0507-rule

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { m: R }
type R: { a: int }
where (a > 1)
```

```lode
m: { a: 1 }
```

Diagnostics: `GBLD0507` 1:4

### gbld0508-union

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: "x" | "y" }
```

```lode
a: "z"
```

Diagnostics: `GBLD0508` 1:4

### gbld0509-tag

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: @A | @B }
```

```lode
a: @C
```

Diagnostics: `GBLD0509` 1:4

### gbld0510-type-not-found

Setup: validate the document against type `T` of the schema.

The position is in the schema.

Schema:

```lode
type T: { a: Nope }
```

```lode
a: 1
```

Diagnostics: `GBLD0510` 1:14

### gbld0511-no-resolver

Setup: validate with no schema resolver registered.

```lode
%schema "s.lode#T"
a: 1
```

Diagnostics: `GBLD0511` 1:9

### gbld0512-blocked

Setup: a schema resolver whose allow-list is empty.

```lode
%schema "s.lode#T"
a: 1
```

Diagnostics: `GBLD0512` 1:9

### gbld0513-pin

Setup: a schema resolver gives `s.lode`, whose content has another digest.

Content of `s.lode`:

```lode
type T: { a: int }
```

```lode
%schema "s.lode#T" sha256:0000000000000000000000000000000000000000000000000000000000000000
a: 1
```

Diagnostics: `GBLD0513` 1:9

### gbld0514-schema-size

Options `MaxSchemaBytes` = `4`.

Setup: a schema resolver gives `s.lode`.

Content of `s.lode`:

```lode
type T: { a: int }
```

```lode
%schema "s.lode#T"
a: 1
```

Diagnostics: `GBLD0514` 1:9

### gbld0515-request-body

Setup: the document is an HTTP request body.

```lode
%schema "s.lode#T"
a: 1
```

Result:

```lode
a:1
```

Diagnostics: `GBLD0515` 1:1

### gbld0516-type-cycle

Setup: validate the document against type `T` of the schema.

The position is in the schema.

Schema:

```lode
type T: U
type U: T
```

```lode
1
```

Diagnostics: `GBLD0516` 2:9

### gbld0517-empty-range

Setup: validate the document against type `T` of the schema.

The position is in the schema.

Schema:

```lode
type T: 5..1
```

```lode
1
```

Diagnostics: `GBLD0517` 1:9

### gbld0518-type-term

Setup: validate the document against type `T` of the schema.

The position is in the schema.

Schema:

```lode
type T: @uuid(string)
```

```lode
1
```

Diagnostics: `GBLD0518` 1:9

### gbld0519-endless-default

Setup: validate the document against type `T` of the schema.

The position is in the schema.

Schema:

```lode
type T: { child: T = {} }
```

```lode
{}
```

Diagnostics: `GBLD0519` 1:22

### gbld0520-excluded-value

Setup: validate the document against type `T` of the schema.

Schema:

```lode
type T: { a: int & != 0 }
```

```lode
a: 0
```

Diagnostics: `GBLD0520` 1:4

### gbld0308-no-json-form

Setup: convert the document to JSON.

```lode
a: @x(1)
```

Diagnostics: `GBLD0308` 1:4

## 11. Vectors that only a program can build

A value that no document can hold has no corpus files.

### gbld0310-noncharacter-string

A program writes a document whose String holds the noncharacter U+FDD0. The writer fails and writes nothing.

Diagnostics: `GBLD0310` 0:0

### build diagnostics

`GBLD0701`, `GBLD0702` and `GBLD0703` are reported by a build, not by reading a document.
