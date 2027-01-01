# GoldBull .NET Projects documentation

The index of every documentation page. The usage guide is for people who use the libraries and tools, and is also
published to [GitHub Pages](https://saileshbellamkonda.github.io/dotnet-projects/). The contributor documentation is for work on this
repository. How the two trees are organized and published: [Documentation](dev/documentation.md).

## Usage guide

### Start here

| Page | What it covers |
|---|---|
| [Overview](guide/index.md) | The products and where each starts |
| [Getting started](guide/getting-started.md) | Where the packages come from and which ones each product needs |
| [Database setup](guide/database-setup.md) | PostgreSQL schema scripts, their order, versions, upgrading and grants |

### Products

| Page | What it covers |
|---|---|
| [Workflow](guide/workflow/index.md) | Engine, storage, REST API and client, schedules, step limits and fairness, step libraries, HTTP requests, the demo |
| [Workflow cloud sign-in and long operations](guide/workflow/cloud-sign-in.md) | Azure and AWS sign-in for `Http/Send`, and waiting for long operations on durable timers |
| [Workflow webhooks](guide/workflow/webhooks.md) | Verified deliveries that start a workflow or raise an event |
| [Workflow data transforms](guide/workflow/transform.md) | CSV, XML and JSON conversion, mapping and templates, with their limits |
| [Workflow cryptography and webhook sending](guide/workflow/crypto-and-webhook-send.md) | Hash, MAC, sign and verify with configured keys, and send signed webhooks |
| [Workflow database steps](guide/workflow/database.md) | Query, change, bulk insert and export with SQL, and how to retry a transaction safely |
| [Workflow file steps](guide/workflow/files.md) | Read, change, pack and unpack files below configured roots |
| [Workflow mail steps](guide/workflow/mail.md) | Send through SMTP or MailKit, sign in with OAuth2, search, read and move messages over IMAP |
| [Workflow file transfer](guide/workflow/file-transfer.md) | SFTP and FTPS steps, host keys and certificates, what a retry and a link do |
| [Workflow Slack steps](guide/workflow/collaboration-slack.md) | Create the Slack app, post messages, show approvals as cards |
| [Workflow Teams steps](guide/workflow/collaboration-teams.md) | Set up a bot or a webhook, post messages, show approvals as cards |
| [Workflow chat approvals](guide/workflow/collaboration-approvals.md) | Decide approvals from Slack or Teams: the user mapper, refusals, claims |
| [Workflow GitHub and GitLab steps](guide/workflow/collaboration-source-control.md) | Least privilege connections, the steps, which calls may repeat |
| [Workflow Azure DevOps steps](guide/workflow/collaboration-azure-devops.md) | Sign-in, limits, the steps, what Azure DevOps does with their text |
| [Workflow Jira steps](guide/workflow/collaboration-jira.md) | Issues and service desk requests, sign-in, who sees a comment |
| [Workflow Kubernetes steps](guide/workflow/kubernetes.md) | The allow lists, what stays refused, applying manifests, jobs and rollouts |
| [Workflow Ansible steps](guide/workflow/ansible.md) | Launch controller or AWX templates within limits, wait for their jobs, read their output |
| [Workflow PowerShell step](guide/workflow/powershell.md) | Run configured scripts on the worker, over SSH or WinRM, and what that does not protect against |
| [Workflow Terraform steps](guide/workflow/terraform.md) | Plan, approve and apply exactly that plan with Terraform or OpenTofu, and read the outputs |
| [Workflow directory steps](guide/workflow/directory.md) | Manage users and group membership in LDAP, Active Directory and Entra ID within allowed trees, domains and groups |
| [Workflow container step](guide/workflow/container.md) | Run allowed images with fixed limits, and what access to the engine means |
| [Workflow messaging with RabbitMQ, Azure Service Bus, Kafka and Amazon SQS](guide/workflow/messaging.md) | Publish, send or produce from a workflow, start workflows from a queue or topic, delivery guarantees |
| [Workflow object storage](guide/workflow/object-storage.md) | S3 and Azure Blob steps, allow lists, signed links, limits |
| [Workflow script step](guide/workflow/script.md) | Run configured programs without a shell, and what that does not protect against |
| [DTFx](guide/dtfx/index.md) | The Durable Task Framework stack: when to use it, authoring activities and orchestrations |
| [NetTiller](guide/nettiller/index.md) | Network-device automation: core engine, drivers, transports, workflow steps, third-party packages |
| [NetTiller on Durable Task](guide/nettiller/durable-task/activities.md) | Activities, governance and telemetry, orchestrations |
| [TextExtract](guide/textextract/index.md) | Declarative text-to-records engine: template language, diagnostics, public API |
| [TextExtract converter](guide/textextract/cli.md) | The `textextract` tool and the converted ntc-templates |
| [Lode](guide/lode/index.md) | Typed configuration and data language: syntax, profiles, schema, diagnostics, .NET binding |
| [Berth](guide/berth/index.md) | Throwaway containers for tests: runtimes, limits across engines, compose, modules |
| [ContainerLab](guide/containerlab/index.md) | Multi-node network test labs with containerlab |
| [ITSM ticket dedup](guide/itsm-ticket-dedup/index.md) | Comparison rules, resolution, the ServiceNow adapter |
| [LogMgmt](guide/logmgmt/index.md) | gRPC log service, PostgreSQL store, Serilog sink, [search API](guide/logmgmt/search.md) and [screen](guide/logmgmt/search-screen.md), [signed checkpoints](guide/logmgmt/checkpoints.md), [OTLP export](guide/logmgmt/export.md), [retention and legal holds](guide/logmgmt/retention.md) |
| [OpsRotaPlus](guide/opsrotaplus/index.md) | On-call rota store, notification vendor adapters, the escalation workflow, the on-call service and its screens |
| [SSH](guide/ssh/index.md) | Overview of the SSH libraries, their pages and their limits |
| [SFTP over SSH](guide/ssh/sftp.md) | The SFTP client and server, their experimental diagnostic id and path rules |

### Libraries

| Page | What it covers |
|---|---|
| [JSON](guide/json/index.md) | The JMESPath and JSON Logic engines |
| [Logging](guide/logging.md) | The localized log-message generator, translations, `GBLOG` diagnostics |
| [Compliance](guide/compliance/index.md) | Data-classification taxonomy and redactors |
| [SAP RFC](guide/sap/index.md) | Destinations, typed calls, table reads, BAPI transactions, health and telemetry over SAP NCo |

### User interface

| Page | What it covers |
|---|---|
| [UI shell](guide/ui/shell.md) | A Blazor application on `Ui.Shell`: sign-in, modules, components, theming |
| [Design tokens](guide/ui/design-tokens.md) | Colour, typography and spacing tokens |
| [Workflow screens](guide/ui/workflow-screens.md) | The workflow Blazor screens of the Server host |
| [Dashboards](guide/dashboards/index.md) | Building and sharing dashboards, hosting them, writing a data source, limits |
| [WebAssembly render mode](guide/ui/webassembly.md) | How the WebAssembly host differs from Server |

## Contributor documentation

New to the code base? Read [Architecture](dev/architecture.md), then [Code standards](dev/code-standards.md), then the
[Development process](dev/development-process.md).

### Standards

| Page | What it covers |
|---|---|
| [Architecture](dev/architecture.md) | Solution layout, tiers, dependency rules, naming, build and package management |
| [Code standards](dev/code-standards.md) | Additions to the `dotnet` skills: naming, code quality, patterns, testing |
| [SQL standards](dev/sql.md) | Additions to the `database:postgresql` skill: schemas, lock order, partitioning, adding a script |
| [Documentation](dev/documentation.md) | How the docs are organized, linked and published |
| [Experimental diagnostic ids](dev/experimental-ids.md) | The id of each experimental feature of the SSH libraries, and the marking rules |

### Process and CI

| Page | What it covers |
|---|---|
| [Development process](dev/development-process.md) | Writing code, build and test commands, Docker-backed tiers, committed-content boundaries |
| [CI](dev/ci.md) | Build scope, pipeline, releases (version numbers, release notes and the changelog), native-AOT smoke host, coverage gate |

### Workflow and DTFx internals

| Page | What it covers |
|---|---|
| [Workflow engine and storage](dev/workflow/engine-and-storage.md) | Dispatch, replay, entities, the PostgreSQL provider |
| [Workflow REST API](dev/workflow/rest-api-and-clients.md) | The OpenAPI shape golden |
| [Workflow step libraries](dev/workflow/step-libraries.md) | The OpsRotaPlus steps, adding a step library, message consumers and the trigger core |
| [DTFx internals](dev/dtfx/internals.md) | Isolation rule, engine constraints, testing orchestrations |

### NetTiller and ContainerLab internals

| Page | What it covers |
|---|---|
| [NetTiller architecture](dev/nettiller/architecture.md) | The `Core*` library, the standalone guarantee, the core boundary |
| [NetTiller design rules](dev/nettiller/design-rules.md) | Engine invariants, SSH carrier rules, engineering rules |
| [NetTiller testing](dev/nettiller/testing.md) | Test projects and doubles, the replay harness, coverage |
| [NetTiller integration tiers](dev/nettiller/integration-tiers.md) | Standalone and workflow integration projects, native-AOT smoke host |
| [NetTiller on DTFx testing](dev/nettiller/dtfx-testing.md) | The orchestration harness and the integration project |
| [Adding a NetTiller driver](dev/nettiller/adding-a-driver.md) | The steps inside the library |
| [NetTiller driver pages](dev/nettiller/drivers/README.md) | Reference URLs and command scenarios per vendor: [Arista](dev/nettiller/drivers/arista.md), [Cisco](dev/nettiller/drivers/cisco.md), [Fortinet](dev/nettiller/drivers/fortinet.md), [FRR](dev/nettiller/drivers/frr.md), [Huawei](dev/nettiller/drivers/huawei.md), [Juniper](dev/nettiller/drivers/juniper.md), [Linux](dev/nettiller/drivers/linux.md), [MikroTik](dev/nettiller/drivers/mikrotik.md), [Nokia](dev/nettiller/drivers/nokia.md), [Palo Alto](dev/nettiller/drivers/paloalto.md), [VyOS](dev/nettiller/drivers/vyos.md) |
| [ContainerLab testing](dev/containerlab/testing.md) | Environment variables, skip versus fail, running each tier, Rancher Desktop and WSL2 |
| [ContainerLab labs](dev/containerlab/labs.md) | Mixed-NOS labs, router nodes, the gated tier |
| [ContainerLab integration tier](dev/containerlab/integration-tier.md) | The NetTiller lab tier: shared labs, lab classes, images, costs |

### TextExtract internals

| Page | What it covers |
|---|---|
| [Specification internals](dev/textextract/spec-internals.md) | Purpose, importer, conversion notice, conformance, the bundle |
| [Converter specification](dev/textextract/converter-spec.md) | The importer and the bundle writer |
| [Conformance coverage](dev/textextract/conformance-appendix-a.md) | Appendix A: the census of the bundled collection |
| [Design decisions](dev/textextract/design-decisions.md) | Appendix C |
| [Test vectors](dev/textextract/test-vectors.md) | Appendices D and E |

### Lode internals

| Page | What it covers |
|---|---|
| [Specification internals](dev/lode/spec-internals.md) | Shared contracts: data model, standard tags, API names, diagnostics, versions, corpus format, glossary |
| [Test vectors](dev/lode/test-vectors.md) | The conformance vectors and their results |
| [Design decisions](dev/lode/design-decisions.md) | Why the language is the way it is |

### Lode test cases

The numbered cases the Lode tests are written from.

| Page | What it covers |
|---|---|
| [Lexical](dev/lode/test-cases/lexical-00001.md) | Encoding, comments, names, numbers and strings |
| [Literals](dev/lode/test-cases/literals-00001.md) | Duration, date, time and bytes literals |
| [Grammar](dev/lode/test-cases/grammar-00001.md) | Documents, separators, blocks and keys |
| [Directives](dev/lode/test-cases/directives-00001.md) | Directives and versions |
| [Data model](dev/lode/test-cases/data-model-00001.md) | Value kinds, equality, tags and standard tags |
| [Diagnostics](dev/lode/test-cases/diagnostics-00001.md) | Diagnostics, and the tests of the packaging promises |
| [Limits](dev/lode/test-cases/limits-00001.md) | Limits of reading |
| [Writer](dev/lode/test-cases/writer-00001.md) | The pretty writer |
| [Canonical](dev/lode/test-cases/canonical-00001.md) | Compact and sorted forms |
| [Json](dev/lode/test-cases/json-00001.md) | JSON transcoding |
| [Serialization](dev/lode/test-cases/serialization-00001.md) | Serialization and polymorphism |
| [Serialization types](dev/lode/test-cases/serialization-00002.md) | Collections, dictionary keys and further bound types |
| [Generator](dev/lode/test-cases/generator-00001.md) | Source generator and registry file |
| [Expressions](dev/lode/test-cases/expressions-00001.md) | Expression syntax and operators |
| [Evaluation](dev/lode/test-cases/evaluation-00001.md) | References, let, spread and standard functions |
| [Imports](dev/lode/test-cases/imports-00001.md) | Host functions and imports |
| [Evaluation limits](dev/lode/test-cases/evaluation-limits-00001.md) | Limits of evaluation |
| [Schema](dev/lode/test-cases/schema-00001.md) | Schema loading and validation |
| [Resolver](dev/lode/test-cases/resolver-00001.md) | Schema references and resolvers |
| [Aspnetcore](dev/lode/test-cases/aspnetcore-00001.md) | ASP.NET Core integration |
| [Http client](dev/lode/test-cases/http-client-00001.md) | HttpClient integration |
| [Conformance](dev/lode/test-cases/conformance-00001.md) | Conformance corpus, hostile input and AOT |

### Other internals

| Page | What it covers |
|---|---|
| [UI shell](dev/ui/shell.md) | Samples and tests |
| [Workflow screens](dev/ui/workflow-screens.md) | Project layout, the approvals demo, testing |
| [WebAssembly render mode](dev/ui/webassembly.md) | Project layout, configuration, hosting, testing |
| [Dashboards](dev/dashboards.md) | Projects, data sources and rights, the browser endpoints, tests |
| [Logging](dev/logging.md) | The in-repository quick start and where log methods live |
| [Compliance](dev/compliance.md) | Rules for contributors |
| [ITSM ticket dedup](dev/itsm-ticket-dedup.md) | Adding another ITSM product, testing, the Durable Task projects |

### Dashboards test cases

The numbered cases the dashboards tests are written from.

| Page | What it covers |
|---|---|
| [Data source contract](dev/dashboards/test-cases/data-contract-00001.md) | Values, queries, results and row links |
| [Definition format](dev/dashboards/test-cases/format-00001.md) | The JSON form and what it preserves |
| [Catalog and store contracts](dev/dashboards/test-cases/catalog-00001.md) | What the screens call and what a store implements |
| [Engine library](dev/dashboards/test-cases/engine-00001.md) | Validation, upgrades, sharing rules, planning, scheduling and cache |
| [Storage](dev/dashboards/test-cases/store-00001.md) | The schema, its routines and the PostgreSQL store |
| [Workflow data source](dev/dashboards/test-cases/data-source-00001.md) | Datasets, permissions and API mapping |
| [View mode](dev/dashboards/test-cases/view-00001.md) | The list and view screens, widget states and refresh |
| [Edit mode](dev/dashboards/test-cases/edit-00001.md) | The builder, saving, conflicts and sharing |
| [Hosting](dev/dashboards/test-cases/hosting-00001.md) | Registration, render modes and product boundaries |
| [Security](dev/dashboards/test-cases/security-00001.md) | The browser endpoints, identity and hostile input |

### SSH libraries

[SSH libraries](dev/ssh/README.md) covers the scope, the algorithms, the specification-only rule and the architecture
checks. [Key store formats](dev/ssh/key-formats.md) defines the known-hosts and authorized-keys files.
[Connection broker](dev/ssh/broker.md) and [session resume](dev/ssh/resume.md) define our own protocols.
[TLS carrier](dev/ssh/tls-carrier.md) and [WebSocket carrier](dev/ssh/websocket-carrier.md) describe how SSH runs inside
TLS and inside a WebSocket, [PROXY protocol](dev/ssh/proxy-protocol.md) how a server behind a relay learns the client's
address, and [call home](dev/ssh/call-home.md) how a server opens the connection to its client.
[The network process of the server](dev/ssh/separation.md) is how a server with operating system accounts is split, and
[the Windows domain checklist](dev/ssh/windows-domain-checklist.md) is the test of those accounts run by hand.
[Session recording](dev/ssh/recording-format.md) says what a server records and how the files are laid out.
[SSH middleware](dev/ssh/middleware.md) has the pipelines of the client and the server, their rules and their limits.

### SSH specification digest

The numbered requirements the SSH libraries are built and tested against, each with its source and the recorded spec
gaps.

| Page | What it covers |
|---|---|
| [Transport](dev/ssh/spec/transport.md) | Packets, negotiation, rekeying, extensions, strict key exchange |
| [Algorithms](dev/ssh/spec/algorithms.md) | Key exchange, signatures, ciphers, MACs, compression, what a plug-in contract must express |
| [Authentication](dev/ssh/spec/authentication.md) | User authentication methods and GSS-API key exchange |
| [Connection](dev/ssh/spec/connection.md) | Channels, sessions, terminals, signals |
| [Keys](dev/ssh/spec/keys.md) | Host key verification, key files, certificates, the agent |
| [Forwarding](dev/ssh/spec/forwarding.md) | TCP and X11 forwarding, SOCKS, HTTP CONNECT, PROXY protocol, call home |
| [SFTP](dev/ssh/spec/sftp.md) | Protocol versions 3 to 6 and extensions |
| [Operations](dev/ssh/spec/operations.md) | Audit, recording, policy, defences, administration, resume, carriers |
| [Experimental drafts](dev/ssh/spec/experimental.md) | Features built from Internet-Drafts |

### SSH test cases

The numbered cases the SSH tests are written from.

| Page | What it covers |
|---|---|
| [Transport 1](dev/ssh/test-cases/transport-00001.md) | Data types and identification |
| [Transport 2](dev/ssh/test-cases/transport-00002.md) | Packets, messages, extension negotiation |
| [Negotiation](dev/ssh/test-cases/negotiation-00001.md) | KEXINIT and algorithm choice |
| [Rekeying](dev/ssh/test-cases/rekey-00001.md) | Triggers and messages during an exchange |
| [Limits](dev/ssh/test-cases/limits-00001.md) | Packet, channel, attempt and time limits |
| [Strict key exchange](dev/ssh/test-cases/strict-kex-00001.md) | Markers, allowed messages, sequence reset |
| [Key exchange](dev/ssh/test-cases/kex-00001.md) | ECDH, ML-KEM hybrids, RSA, plugged-in methods |
| [Host keys](dev/ssh/test-cases/hostkey-00001.md) | Verification and signatures |
| [Host key trust](dev/ssh/test-cases/trust-00001.md) | Unknown, changed and revoked keys, key stores in use |
| [Key stores of both sides](dev/ssh/test-cases/stores-00001.md) | Consumer stores on a client and a server |
| [Host keys in DNS](dev/ssh/test-cases/sshfp-00001.md) | SSHFP records |
| [Ciphers](dev/ssh/test-cases/cipher-00001.md) | AES-CTR, AES-GCM, plugged-in ciphers |
| [MAC](dev/ssh/test-cases/mac-00001.md) | HMAC and tag failures |
| [Compression](dev/ssh/test-cases/compression-00001.md) | zlib and delayed compression |
| [Keys](dev/ssh/test-cases/keys-00001.md) | Public and private key files, key stores |
| [Operating system accounts](dev/ssh/test-cases/accounts-00001.md) | Accounts, names and login keys read as the user |
| [Login keys of a home folder](dev/ssh/test-cases/authorized-keys-00001.md) | Text `authorized_keys`, the two files and their changes |
| [Legacy algorithms](dev/ssh/test-cases/legacy-00001.md) | The separate legacy package |
| [CNSA profile](dev/ssh/test-cases/cnsa-00001.md) | RFC 9212 |
| [Published vectors](dev/ssh/test-cases/vectors-00001.md) | Known answers from third-party vector files |
| [Log warnings](dev/ssh/test-cases/logging-00001.md) | What a side writes to its log |
| [Authentication messages](dev/ssh/test-cases/auth-messages-00001.md) | Message and method field layouts, malformed input |
| [Client authentication](dev/ssh/test-cases/auth-client-00001.md) | What a client sends and accepts, method order, banners |
| [Public key authentication](dev/ssh/test-cases/auth-publickey-00001.md) | Shared authentication rules, queries, signatures |
| [Password authentication](dev/ssh/test-cases/auth-password-00001.md) | Password and password change |
| [Keyboard-interactive authentication](dev/ssh/test-cases/auth-interactive-00001.md) | Prompts and responses |
| [Host-based authentication](dev/ssh/test-cases/auth-hostbased-00001.md) | Host key and host name checks |
| [Connection](dev/ssh/test-cases/connection-00001.md) | Channels, windows, global requests |
| [Sessions](dev/ssh/test-cases/session-00001.md) | Shell, exec, terminal, environment, signals, exit status |
| [Client sessions](dev/ssh/test-cases/session-client-00001.md) | What a client sends and reports for shells, commands and subsystems |
| [Session requests](dev/ssh/test-cases/session-requests-00001.md) | Request parsing, start rules, subsystem dispatch |
| [Connecting](dev/ssh/test-cases/connect-00001.md) | Connect, refusal of host keys, cancellation, time limits |
| [Client](dev/ssh/test-cases/client-00001.md) | Pool, keepalive, reconnect |
| [Server](dev/ssh/test-cases/server-00001.md) | Listening, connections, limits, hosting |
| [Server authentication](dev/ssh/test-cases/server-auth-00001.md) | Handler outcomes and authorization |
| [Server handlers](dev/ssh/test-cases/server-handlers-00001.md) | Requests, handler faults, subsystems |
| [Monitor protocol](dev/ssh/test-cases/monitor-00001.md) | Codec, limits, states and rates |
| [Network process](dev/ssh/test-cases/separation-00001.md) | Start, protocol, sessions, failure and limits |
| [Network process requests](dev/ssh/test-cases/separation-00003.md) | Requests of the server, telemetry |
| [Operations](dev/ssh/test-cases/operations-00001.md) | Recording, administration, call home and refusals of a separated server |
| [Network process on Windows](dev/ssh/test-cases/windows-00001.md) | Token, job, handover, feed pipe and start checks |
| [Server telemetry](dev/ssh/test-cases/server-telemetry-00001.md) | Activities, metrics, redaction |
| [Terminal handlers](dev/ssh/test-cases/terminal-00001.md) | Linux and Windows terminal handlers |
| [Extension model](dev/ssh/test-cases/extensions-00001.md) | Verbs, start-up check, consumer algorithms |
| [TCP forwarding](dev/ssh/test-cases/forwarding-tcp-00001.md) | Local and remote forwarding, jump hosts |
| [Forwarding from a client](dev/ssh/test-cases/forwarding-client-00001.md) | What a client reports when a forwarding is refused |
| [SOCKS5](dev/ssh/test-cases/socks5-00001.md) | Dynamic forwarding |
| [HTTP CONNECT](dev/ssh/test-cases/http-connect-00001.md) | Proxy endpoint and its authentication |
| [X11](dev/ssh/test-cases/x11-00001.md) | X11 forwarding and cookies |
| [Carriers](dev/ssh/test-cases/carriers-00001.md) | Outbound proxy, TLS, WebSocket, PROXY protocol |
| [Call home](dev/ssh/test-cases/call-home-00001.md) | Server-initiated connections |
| [SFTP version 3](dev/ssh/test-cases/sftp-v3-00001.md) | Requests, attributes and status codes |
| [SFTP versions 4 to 6](dev/ssh/test-cases/sftp-v4-v6-00001.md) | What the later versions add |
| [SFTP extensions](dev/ssh/test-cases/sftp-extensions-00001.md) | Copy, space and limit extensions |
| [SFTP server and client](dev/ssh/test-cases/sftp-server-00001.md) | Confinement, quotas, resume and bulk transfer |
| [Agent protocol](dev/ssh/test-cases/agent-00001.md) | Messages, constraints, lock |
| [Agent forwarding](dev/ssh/test-cases/agent-00002.md) | Endpoint, client, forwarding |
| [GSS-API](dev/ssh/test-cases/gssapi-00001.md) | Authentication and key exchange |
| [X.509](dev/ssh/test-cases/x509-00001.md) | Certificate keys and chains |
| [Public key subsystem](dev/ssh/test-cases/publickey-subsystem-00001.md) | Key management operations |
| [Public key subsystem with accounts](dev/ssh/test-cases/publickey-accounts-00001.md) | Key management written as the user |
| [Signers](dev/ssh/test-cases/signers-00001.md) | Certificate store and PKCS#11 signing |
| [Audit](dev/ssh/test-cases/audit-00001.md) | Events, chain, syslog, telemetry |
| [Recording](dev/ssh/test-cases/recording-00001.md) | Session recording |
| [Policy](dev/ssh/test-cases/policy-00001.md) | Access policy and approval |
| [Defences](dev/ssh/test-cases/defence-00001.md) | Rate limits, lockout, address lists |
| [Administration](dev/ssh/test-cases/admin-00001.md) | List, watch, end, reload, drain |
| [Automation](dev/ssh/test-cases/automation-00001.md) | Prompt automation and control sequences |
| [Broker](dev/ssh/test-cases/broker-00001.md) | Shared connection between processes |
| [Resume](dev/ssh/test-cases/resume-00001.md) | Session resume |
| [Certificates](dev/ssh/test-cases/certificates-00001.md) | User and host certificates |
| [Signature files](dev/ssh/test-cases/sshsig-00001.md) | SSHSIG sign and verify |
| [Host key rotation](dev/ssh/test-cases/rotation-00001.md) | Advertisement and proof |
| [Draft extensions](dev/ssh/test-cases/draft-extensions-00001.md) | Server preference, pre-authentication, CNSA 2.0 |
| [Post-quantum](dev/ssh/test-cases/post-quantum-00001.md) | ML-DSA, composite, ML-KEM, KEM authentication |
| [Testing kit](dev/ssh/test-cases/testing-kit-00001.md) | In-memory transport and fake peers |
| [Command-line tools](dev/ssh/test-cases/cli-00001.md) | Key generation, SFTP, server host |
| [Order of server checks](dev/ssh/test-cases/middleware-00001.md) | Refusal order and audit events with no middleware |
| [Drain, idle time and records](dev/ssh/test-cases/middleware-00002.md) | Listens, agent and X11 decisions, idle and admission time |
| [Middleware registration](dev/ssh/test-cases/middleware-00003.md) | Order, builder, start checks and the runner |
| [Server request middleware](dev/ssh/test-cases/middleware-00004.md) | Logins, requests, forwarding, attach, reload |
| [Server connection middleware](dev/ssh/test-cases/middleware-00005.md) | Admission, refusal and time limit |
| [Client middleware](dev/ssh/test-cases/middleware-00006.md) | Connects, operations, pools, tunnels and the broker |
| [SFTP middleware](dev/ssh/test-cases/middleware-00007.md) | File operations of server and client |
| [Middleware in the test kit](dev/ssh/test-cases/middleware-00008.md) | The fake server with registrations |

## AI assistant instructions

AI assistants share one set of instruction files, all deferring to these docs. [The agent guide](../CLAUDE.md) is the
canonical repository-wide guide, and [`.claude/rules/`](../.claude/rules/) holds the path-scoped rules. General C#,
Razor, MSBuild and planning guidance comes from plugin skills.
