# Container images

The images that the Berth packages pull by themselves and that the repository's tests name. Each is referenced as
`name:tag@sha256:digest`: the digest decides which image is pulled, and the tag says which version it is.

A digest never moves, so such a reference gets no security fixes until it is changed. The licences of the images are
their publishers' own: see [Image licences](modules.md#image-licences).

## Pulled by the packages

The library and some modules pull these besides the image that you pass to a builder. `servercore` is chosen by the
Windows version of the engine.

| Image | Version | Digest | Used by |
|---|---|---|---|
| `alpine/socat` | `1.8.0.3` | `sha256:beb4a68d9e4fe6b0f21ea774a0fde6c31f580dde6368939ed70100c5385b015e` | the library |
| `datalust/seq` | `2025.2` | `sha256:868a12e93ec0b8c993767a7dd4cd6c8ebc441511c79e4cfac66c911f62d4db65` | `Seq` |
| `docker` | `29-cli` | `sha256:cc8dfc3346c62e18fef4a763004e6a4a09edbe23c2796b5a531bc416fea27439` | the library |
| `mcr.microsoft.com/azure-storage/azurite` | `3.28.0` | `sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375` | `EventHubs` |
| `mcr.microsoft.com/mssql/server` | `2022-CU14-ubuntu-22.04` | `sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74` | `ServiceBus` |
| `mcr.microsoft.com/windows/servercore` | `ltsc2022` | `sha256:bd297a590b34334c6985e02727de43f3bdb9b7e4b0eed94c847321424f7f849a` | the library |
| `mcr.microsoft.com/windows/servercore` | `ltsc2025` | `sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95` | the library |
| `selenium/video` | `ffmpeg-4.3.1-20230306` | `sha256:c9432066e752971bd32ac15effa66393ac0bfc1c63d6635e5de0f3aa36fcefb4` | `WebDriver` |
| `testcontainers/sshd` | `1.4.0` | `sha256:bdae17f702908bee93c877ab3e97eddd782e2fb5bdd23a9f29869b9a87b30acd` | the library |

## Run by the tests

A module marked "not run" is built in CI, but its containers are not started.

| Image | Version | Digest | Used by |
|---|---|---|---|
| `alpine` | `3.20.0` | `sha256:77726ef6b57ddf65bb551896826ec38bc3e53f75cdde31354fbffb4f25238ebd` | library tests |
| `alpine/socat` | `1.8.0.3` | `sha256:beb4a68d9e4fe6b0f21ea774a0fde6c31f580dde6368939ed70100c5385b015e` | library tests |
| `amazon/dynamodb-local` | `1.21.0` | `sha256:bd10279256d657b3637862ab813b3b7f1c3438395ac318ccd99b62c17f35d2d3` | `DynamoDb` (not run) |
| `apache/artemis` | `2.58.0` | `sha256:6ab6342e05768a6b174b5c55fd0bf89276e69709f217f52cb5b5344e25d1aa6f` | `ActiveMq` |
| `apache/kafka` | `4.1.1` | `sha256:0bc1bb2478f45b6cea78864df86acdc11e8df2c5172477819a4d12942cbe5d40` | `Kafka` |
| `apache/kafka-native` | `4.4.0` | `sha256:11fde816adf384402de9f3e57aeaf2c3722ba0671610247817688d07441714b4` | `Kafka` |
| `apachepulsar/pulsar` | `3.0.9` | `sha256:480856a9ab7cf72936cebd3fa21489647b94a4a8204e1706c632a36047e97b8b` | `Pulsar` |
| `apachepulsar/pulsar` | `4.0.2` | `sha256:8c0729055f56a8e30dec5d3cc7f85bd1aea9485858e95da57b96b9e43833b910` | `Pulsar` |
| `arangodb` | `3.12.15` | `sha256:057850a585157fb7d70817a39ee42242155780379573e5d8638d1f2ce593b38e` | `ArangoDb` |
| `atmoz/sftp` | `alpine` (published 2026-12-23) | `sha256:cf3fbb95fb4577657af5962164a3dc020df68d56ad416014f5b9fafdec62dbb3` | `Sftp` |
| `axllent/mailpit` | `v1.30` | `sha256:5a49a77c5bdbe7c5474450b4f46348d09949df3695257729c93a30369382d4f6` | `Mailpit` |
| `busybox` | `1.36.1` | `sha256:73aaf090f3d85aa34ee199857f03fa3a95c8ede2ffd4cc2cdb5b94e566b11662` | library tests |
| `cassandra` | `5.0.6` | `sha256:f56458c007cf111c663a23bd19d8e49a4228212b02a46c080f5384ded47ade6f` | `Cassandra` |
| `changemakerstudiosus/papercut-smtp` | `7.0.2` | `sha256:edaad598b6d2f84e73e9f7f7f3e05f04da54677643664854c7a141fabd5835f7` | `Papercut` |
| `chromadb/chroma` | `0.5.15` | `sha256:7c44cf61eb3f210fa8641c6c943d5621b9626ce863d89247183ffde37717e576` | `Chroma` |
| `chromadb/chroma` | `1.5.9` | `sha256:1e0b73a187a28757c572acba508c46f48c9e8b0acaf5c20e6d95cdedce1acdf6` | `Chroma` |
| `clickhouse/clickhouse-server` | `26.8.80.15-alpine` | `sha256:fafcca516bcb58be40b57d948e80b0e2cffa8d0dad3b8e1caa08043dc19ff5aa` | `ClickHouse` |
| `cockroachdb/cockroach` | `v23.1.30` | `sha256:498fd3fe0624f317551a16c9a0ac14c274b9ece1a174ae345f2d6cd81f4059df` | `CockroachDb` |
| `confluentinc/cp-kafka` | `6.1.9` | `sha256:96954c63c443ea33a3e36a00a8ebcfe43d2b52cc58da1222bf48ba2bd87da61f` | `Kafka` |
| `confluentinc/cp-kafka` | `7.5.12` | `sha256:997883c60e6f1207fb5f779c7a8fdae57312a17f446fd5ea3eb8b73f52d4a1cf` | `Kafka` |
| `confluentinc/cp-kafka` | `8.2.4` | `sha256:58e544adba6a825389ab56dad5f8a1c72d9bbcdcf077e275473f1aff22e2cd76` | `Kafka` |
| `confluentinc/cp-kcat` | `8.2.5` | `sha256:b2529688d209dcd7f18cff27c5352020b4f3338c3d20924f108e7da3365db07d` | `Kafka` |
| `confluentinc/cp-schema-registry` | `6.1.9` | `sha256:910a2f0b74b4b4155edb63bf7955b81b3998e5fddd5fb06bc671034f83cf7a2d` | `Kafka` |
| `consul` | `1.15.4` | `sha256:10084bbbed746968b0b9f8edab2f8552e44f117e35b88153a5e0a3ad1e15aa1a` | `Consul` |
| `container-registry.oracle.com/database/free` | `23.26.4.0-lite-amd64` | `sha256:51836f712638fff7fd6d9cf8fe2d8cc91b3bd910aaad30292eb9c58935cbce5f` | `Oracle` |
| `couchbase` | `community-7.0.2` | `sha256:19698d38ea39a37df127b8aedc8a0a636e6b70d05dac2ff8ae8bd7eb23367bfe` | `Couchbase` (not run) |
| `couchdb` | `3.3.3` | `sha256:307a3f5276f64c0db28f226b7b5c180b8f2c851afa681cfb4fbb1b1fe7fd5587` | `CouchDb` |
| `curlimages/curl` | `8.00.1` | `sha256:9e886c104cae1072f7874c9c214f77c6758f2e8a477234e32eda5fcbfa41f225` | library tests |
| `datalust/seq` | `2025.2.15571` | `sha256:c211452d7f9b7c124a6883d8fa1ad833f276e4aaee3b626beab1eb9675364708` | `Seq` (not run) |
| `docker` | `29.8.1-cli` | `sha256:018edbc908e08fcc9dbf029c812c34251e9b4719e6f71ca0e5eae2a987d014ca` | library tests |
| `docker` | `29.8.1-dind` | `sha256:3f3c01aaaebf7cce837356b688b7c059a4749f10bd7660dec7c58fc454a283f0` | library tests |
| `docker.redpanda.com/redpandadata/redpanda` | `v22.2.13` | `sha256:87ad4244aa5471df5efc20e513b4d829aedba72ceb7d34aa1ced2302364616cb` | `Redpanda` |
| `eclipse-mosquitto` | `2.0.22` | `sha256:6852da90a65dfff7aa3a1c8b249e92bb83c17ea8bbcce56bedff8707332a1a29` | `Mosquitto` |
| `elasticsearch` | `9.5.2` | `sha256:38198f65c5ed1313b2bc490bf913c6fe46e512d38e70af4e3b4e8e648af4ed42` | `Elasticsearch` |
| `floci/floci` | `1.5.13` | `sha256:9cce05d44860a0074bffc8eaddafd4f468da66428f3e9fcb2db5d61266a3b9d4` | `Floci` |
| `fsouza/fake-gcs-server` | `1.47.8` | `sha256:0eeaaeba5385c7274e8b11a9ff145569799bf17fdb8ba69226a88ff231ad0b44` | `FakeGcsServer` |
| `gcr.io/google.com/cloudsdktool/google-cloud-cli` | `582.0.0-emulators` | `sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f` | `Bigtable`, `Firestore`, `PubSub` |
| `ghcr.io/goccy/bigquery-emulator` | `0.4.4` | `sha256:967b9efed8c5d0228b8f0370ce37c387df8a799ad53a34c2e96f6a8dfcb0dda2` | `BigQuery` |
| `ghcr.io/shopify/toxiproxy` | `2.12.0` | `sha256:9378ed52a28bc50edc1350f936f518f31fa95f0d15917d6eb40b8e376d1a214e` | `Toxiproxy` |
| `grafana/grafana` | `12.2.7` | `sha256:02193eaeb4a805593f0a2111e9385fc59d7b8cf76e69cfc3145e12ca944b8b17` | `Grafana` |
| `hashicorp/vault` | `2.2.0` | `sha256:e0acd3c681bdf57f002d7214e5d050b876e1704678005c6b0406dd96a65be919` | `Vault` |
| `icr.io/db2_community/db2` | `12.1.0.0` | `sha256:feaf79431bedf185b1fc8fcf2ac2ae020be54eb78e774d44bf467da55e63e1e2` | `Db2` (not run) |
| `influxdb` | `2.7.12` | `sha256:3de4b6d4a18415d3d0e3b1c6409be46630bf6e5a01fcab3000b00c5c809128df` | `InfluxDb` |
| `jacobalberty/firebird` | `2.5-sc` | `sha256:bc359ae5b0b30cffeae68d9e3cca662a85e72faa4d6c10fba882e2a2263e61b5` | `FirebirdSql` |
| `jacobalberty/firebird` | `2.5-ss` | `sha256:6efd02fc057818e3f9b5da77d56997bafd883a582e666cf7e5371aefec7f84ac` | `FirebirdSql` |
| `jacobalberty/firebird` | `v3.0.10` | `sha256:765807beb822a182205259dbcadf5b06df66fa6c51a746ac67d48deb981026d7` | `FirebirdSql` |
| `jacobalberty/firebird` | `v4.0.2` | `sha256:aebff0bb0b7833d38608c707b8d183356e811b864b790e88232c10159d8c5b81` | `FirebirdSql` |
| `janusgraph/janusgraph` | `1.0.0` | `sha256:164893be6d2bb20d07729413fbae7e844d26ddbb2ebdad4cd3bad9187f464faa` | `JanusGraph` |
| `kurrentplatform/kurrentdb` | `25.1.4` | `sha256:455ce2af7120d8fc72ea2d51a80321d12334e7ed409a7d0357f05f32a9f91f41` | `KurrentDb` |
| `mariadb` | `10.10.7` | `sha256:334b315c10e5d0db1dc2305bfa27f7760335272a157364158dc30b10b70dfa9b` | `MariaDb` |
| `mcr.microsoft.com/azure-messaging/eventhubs-emulator` | `latest` (1.0.0, published 2026-06-30) | `sha256:be413f0d59541621879e6d197d73f64f3b3ac5fa45861641fdc1430252b8b44b` | `EventHubs` |
| `mcr.microsoft.com/azure-messaging/servicebus-emulator` | `latest` (1.0.0, published 2026-07-01) | `sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3` | `ServiceBus` |
| `mcr.microsoft.com/azure-storage/azurite` | `3.28.0` | `sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375` | `EventHubs` |
| `mcr.microsoft.com/azure-storage/azurite` | `3.36.0` | `sha256:76b8127d608fab8287a14a4bfeb9a5502cdcffb4bf1e86f09f324ebb0e70edba` | `Azurite` |
| `mcr.microsoft.com/azuredataexplorer/kustainer-linux` | `latest` (published 2026-12-25) | `sha256:8ee6cfdc24cc9f247f12018240e71fbac6887514e25933e31485fe703b4e1cfc` | `Kusto` (not run) |
| `mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator` | `vnext-preview` (EN20261202) | `sha256:84c17aaea89478e4bad9a6136ef3980952c4e19d482d82306c8d756127082c37` | `CosmosDb` |
| `mcr.microsoft.com/dotnet/aspire-dashboard` | `13` | `sha256:cb04a30c7b815476474184564635f60c206d78855261731d8d99a6549bbf483a` | `AspireDashboard` |
| `mcr.microsoft.com/mssql/server` | `2022-CU14-ubuntu-22.04` | `sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74` | `MsSql`, `ServiceBus` |
| `mcr.microsoft.com/playwright` | `v1.55.1` | `sha256:2f29369043d81d6d69a815ceb80760f55e85f5020371ad06a4d996f18503ad1c` | `Playwright` |
| `mcr.microsoft.com/playwright` | `v1.62.1` | `sha256:dcc5531e97840b9b5e794f2814476b21571c5124a3fca2267d73041f56e7580e` | `Playwright` |
| `mcr.microsoft.com/windows/servercore` | `ltsc2025` | `sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95` | library tests |
| `milvusdb/milvus` | `v2.3.10` | `sha256:cf484d4ed5a29d4f33664152a0793aeff6b19a03da8f7ce07a9a4834ce2ed2dd` | `Milvus` |
| `mongo` | `4.4.30` | `sha256:4be76f674fc4b27859816811b8baa3c51830eb1dbf4ca81a51e26b79edd662ef` | `MongoDb` |
| `mongo` | `5.0.32` | `sha256:5e3e87afd24d75e722884d777c5713d254f7e88ba65381b5d6484f75a21b73e3` | `MongoDb` |
| `mongo` | `6.0.27` | `sha256:03cda579c8caad6573cb98c2b3d5ff5ead452a6450561129b89595b4b9c18de2` | `MongoDb` |
| `mongodb/mongodb-atlas-local` | `8.0.32` | `sha256:1985314b0ded756ba965e0f400d17406b7a89bec659d4763a490f42f006e4fbd` | `MongoDbAtlasLocal` (not run) |
| `mysql` | `8.0.28` | `sha256:e9fee3e714fd69cd2ccfa0c6a141fac0a60f2a02f72d43c0e7055601aaf481b0` | `MySql` |
| `mysql` | `8.0.45` | `sha256:a3dff78d876222746a0bacc36dd7e4bf9e673c85fb7ee0d12ed25bd32c43c19b` | `MySql` |
| `nagyesta/lowkey-vault` | `7.3.74-ubi10-minimal` | `sha256:a1c0c0ddaecd7adeef30ee242fc3066ef3768b4f702a2a6b0409712294547b71` | `LowkeyVault` |
| `nats` | `2.9.25` | `sha256:00e8be056a52303b8462161e443d5dca02115cbbed7562da42943857a33bf385` | `Nats` |
| `neo4j` | `5.4.0` | `sha256:e625de2c59795afe0d58c81aed32a3771858e069c537123fb55ae958246cd66b` | `Neo4j` |
| `nginx` | `1.26.3-alpine3.20` | `sha256:1eadbb07820339e8bbfed18c771691970baee292ec4ab2558f1453d26153e22d` | library tests |
| `ollama/ollama` | `0.17.7` | `sha256:0ff452f6a4c3c5bb4ab063a1db190b261d5834741a519189ed5301d50e4434d1` | `Ollama` |
| `opensearchproject/opensearch` | `2.12.0` | `sha256:645d3d9390ade7ebef988d3c9bc61a6616f1863ff41efe97e2347d6bf7972504` | `OpenSearch` |
| `postgres` | `15.1` | `sha256:02547253a07e6edd0c070caba1d2a019b7dc7df98b948dc9a909e1808eb77024` | `XunitV3` |
| `postgres` | `15.17` | `sha256:f30e3de0ac9cc938dac627ef2231099867c694b5f949fadb924c8c977428c399` | `PostgreSql` |
| `postgres` | `15.17-alpine` | `sha256:09e4f20b14ddb3dfe3a0c825b206032aaf8f28300ba2070c0b60fc1c10c6abc7` | `PostgreSql`, library tests |
| `qdrant/qdrant` | `v1.13.4` | `sha256:318c11b72aaab96b36e9662ad244de3cabd0653a1b942d4e8191f18296c81af0` | `Qdrant` |
| `quay.io/coreos/etcd` | `v3.5.5` | `sha256:89b6debd43502d1088f3e02f39442fd3e951aa52bee846ed601cf4477114b89e` | `Milvus` |
| `quay.io/keycloak/keycloak` | `21.1.2` | `sha256:3408c186dde4a95c2b99ef1290721bf1d253d64ba3a1de0a46c667b8288051f0` | `Keycloak` |
| `quay.io/keycloak/keycloak` | `25.0.6` | `sha256:82c5b7a110456dbd42b86ea572e728878549954cc8bd03cd65410d75328095d2` | `Keycloak` |
| `quay.io/keycloak/keycloak` | `26.0.8` | `sha256:09a381c715ab0b111835b70f2905955274843a219c6f27efb348e4d9f4086858` | `Keycloak` |
| `questdb/questdb` | `10.0.1` | `sha256:67eaed863ebb2383227919ea9a5499a4a39ceca3862c20b974c84a10e11cdf89` | `QuestDb` |
| `rabbitmq` | `3.11.28` | `sha256:d3a929ba16d0da7f3e495949139f73ee1c79ad4f87821ce8b43514f2c376d4fd` | `RabbitMq` |
| `rancher/k3s` | `v1.26.2-k3s1` | `sha256:a0a409f92f0d0a51b5688f055327035ad3bb8fba5ef73f698c5fb09481039804` | `K3s` |
| `ravendb/ravendb` | `5.4-ubuntu-latest` | `sha256:169bd94471f0692a1cc6c6c1cc0062fa109d9c5051d7c8e858da709ba9d44836` | `RavenDb` (not run) |
| `redis` | `7.0.15` | `sha256:352c1fdadc91926edda08f45aeb3f27f37194c2f14101229c0523a11195c96e3` | `Redis` |
| `rustfs/rustfs` | `1.1.0` | `sha256:2b7ab5b97481d4670de29826b09999ec809ad94e1825cec39642023477742620` | `RustFs` |
| `selenium/standalone-chrome` | `110.0` | `sha256:67185e70f55740ebe1920b132169ad9904c3fd6115ade639e0fe231b1ec5d4f7` | `WebDriver` |
| `semitechnologies/weaviate` | `1.26.14` | `sha256:be4afbbbb56bd35457076c5c01a5eb5d0aa544563706bd5477d4bfa68cc03a5c` | `Weaviate` |
| `temporalio/temporal` | `1.5.1` | `sha256:597a5dbbcc6e7716b326dde4a51622d5ea0879eb0cf06ff8a94381361d0a987d` | `Temporal` |
| `testcontainers/helloworld` | `1.3.0` | `sha256:0583316c97e9ce0b4e2e5029c2c5efb4895e0cfdb412c69474ae38a7ab7815d6` | library tests |
| `typesense/typesense` | `28.0` | `sha256:6955c02616216b3464880b5324e4ca4f0a43ac228d1494ba33e8b79cc6d79ad3` | `Typesense` |
