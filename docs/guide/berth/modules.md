# Berth modules

A module is a package `GoldBull.Berth.Modules.<Name>` with a builder for one product. Its package read-me shows how to
use it.

## Where they are tested

"Tested" means that the repository's CI runs the module's container tests on that runtime, with the image versions that
the tests name. Another image version or runtime may work, but nothing checks it.

| Modules | `docker` | `nerdctl` | `wslc` | `wsl` |
|---|---|---|---|---|
| `PostgreSql`, `Redis` | Tested | Tested | Tested | Tested |
| `K3s` | Tested | Not tested | Tested, runs on `wsl` | Tested |
| `EventHubs`, `Playwright`, `ServiceBus`, `WebDriver` | Tested | Does not run | Tested | Tested |
| All others that are tested | Tested | Not tested | Tested | Tested |
| `Couchbase`, `Db2`, `DynamoDb`, `Kusto`, `MongoDbAtlasLocal`, `RavenDb`, `Seq` | Not tested | Not tested | Not tested | Not tested |

The modules use Linux images, so none of them runs on the `windows` runtime.

All others that are tested:

- Databases: `ArangoDb`, `Cassandra`, `ClickHouse`, `CockroachDb`, `CouchDb`, `FirebirdSql`, `InfluxDb`,
  `JanusGraph`, `MariaDb`, `MongoDb`, `MsSql`, `MySql`, `Neo4j`, `Oracle`, `QuestDb`
- Search, vectors and models: `Chroma`, `Elasticsearch`, `Milvus`, `Ollama`, `OpenSearch`, `Qdrant`, `Typesense`,
  `Weaviate`
- Messaging and workflow: `ActiveMq`, `Kafka`, `KurrentDb`, `Mosquitto`, `Nats`, `Pulsar`, `RabbitMq`, `Redpanda`,
  `Temporal`
- Cloud emulators: `Azurite`, `BigQuery`, `Bigtable`, `CosmosDb`, `FakeGcsServer`, `Firestore`, `Floci`,
  `LowkeyVault`, `PubSub`, `RustFs`
- Tools: `AspireDashboard`, `Consul`, `Grafana`, `Keycloak`, `Mailpit`, `Papercut`, `Sftp`, `Toxiproxy`, `Vault`

`GCloud` holds no code; it brings `BigQuery`, `Bigtable`, `Firestore` and `PubSub`.

The seven modules of the last table row are built, but CI does not run them: the terms of their images do not clearly
allow test runs, ask for a paid licence or an account, or limit testing. The Neo4j Enterprise image and the Confluent Schema
Registry are not run either.

The library itself is tested on all five runtimes; on `windows` only with the tests that use Windows containers.

## Image licences

The images are not part of the packages and have their own licences. Read the module's package read-me and the
publisher's terms before you use one. [Container images](images.md) lists the versions and digests that the repository
names.

A module accepts terms for you:

| Module | What it accepts |
|---|---|
| `MsSql` | SQL Server terms (`ACCEPT_EULA=Y`) |
| `Kusto` | Kusto emulator terms (`ACCEPT_EULA=Y`) |
| `ServiceBus` | SQL Server terms, for the SQL Server container it creates by default |

You accept with a call on the builder:

| Module | Call |
|---|---|
| `Db2`, `EventHubs`, `Seq`, `ServiceBus` | `WithAcceptLicenseAgreement(true)` |
| `Neo4j`, Enterprise Edition only | `WithEnterpriseEdition(true)` |

Using, or already pulling, the image accepts or falls under terms:

| Module | Terms |
|---|---|
| `Couchbase`, `RavenDb`, `KurrentDb` | The publisher's agreement |
| `Db2` | IBM's agreement, also for downloading |
| `Kafka` with `confluentinc` images | Confluent Community or Enterprise License |
| `Redpanda` | Redpanda's community or Business Source License |
| `Elasticsearch` | Elastic License 2.0 |
| `CosmosDb`, `Oracle`, `DynamoDb` | Microsoft's, Oracle's and Amazon's terms |

Check that the licence permits your use:

| Module | Point to check |
|---|---|
| `MongoDbAtlasLocal` | Needs a bought MongoDB Atlas subscription |
| `MongoDb` | Server Side Public License |
| `Vault` from 1.15, `Consul` from 1.17 | Business Source License |
| `ArangoDb` from 3.12 | The publisher's terms disagree; the file in the image allows evaluation only, not testing |
| `CockroachDb` | Cockroach Software License since 18 November 2024: without a key, non-production use only |
| `Kusto` | No use for commercial, non-profit or revenue-generating activities |
| `DynamoDb` | DynamoDB Local needs an AWS account in good standing |
| `Oracle` with a Free image | At most 2 CPUs, 2 GB of memory and 12 GB of user data; no patches or support |
| `Oracle` with a `gvenzl` `slim` image | The terms cover unmodified programs; the image removes components |
| `Playwright`, `WebDriver` with Chrome | The browser is under Google's terms; Playwright's image also holds Widevine |
| `Grafana`, `Typesense` | AGPL-3.0 and GPL-3.0 |
| `WebDriver` with `WithRecording` | The recording image holds an FFmpeg build that is not redistributable |

The package itself also pulls `testcontainers/sshd` to expose host ports, `docker:29-cli` to read compose files and the
[stand-in images](across-engines.md#stand-in-images) to connect Windows and Linux containers.
