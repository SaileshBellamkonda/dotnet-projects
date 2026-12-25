# GoldBull.Connections.PostgreSQL

Keeps the OAuth2 tokens of `GoldBull.Http` and `GoldBull.Connections` in PostgreSQL, so that several worker processes
share them. One worker at a time refreshes a token, and a refresh token that the server replaces is kept for all of them.

```csharp
services.AddNpgsqlDataSource(connectionString);
services.AddPostgreSqlOAuth2TokenStore(options =>
{
	options.Namespace = "billing-production";
	options.EncryptionKey = "secret:file:tokens/key";
});
```

The store takes the place of every other `IOAuth2TokenStore`, whichever is registered first. One registered after it
stops the host.

`Namespace` (1 to 128 characters) keeps the hosts and environments that share a database apart. Workers that share a
refresh token use the same one.

## Deployment

PostgreSQL 16 or later. The package holds the scripts in `database/postgresql`. Run `core` first, then `connections`, as
a superuser or a member of `goldbull_owner`. A script can run again.

```bash
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/connections/00001-baseline.pgsql
```

## Privileges

The role of the application needs no right on the table:

```sql
GRANT USAGE ON SCHEMA connections TO app_role;
GRANT EXECUTE ON ALL ROUTINES IN SCHEMA connections TO app_role;
```

## Encryption key

The key is 32 random bytes written as base64, for example from `openssl rand -base64 32`. `EncryptionKey` is a secret
reference (`secret:env:`, `secret:config:`, `secret:file:` or a scheme of your own resolver), never the key itself. Tokens
are encrypted with AES-256-GCM and are bound to their namespace and key. The database never sees the key.

To change the key, set the new one as `EncryptionKey` and the old one as `PreviousEncryptionKey`, and restart every
worker. The store writes with the current key and reads with both. A kept token is written again only when it is
refreshed, and the host does not start while a row of its namespace decrypts with neither key. Before you remove
`PreviousEncryptionKey`, or change the key a second time, delete the rows that were not updated since the change. Rows of
clients whose settings changed are never used again and are among them:

```sql
DELETE FROM connections.oauth2_tokens WHERE namespace = 'billing-production' AND updated_at < '2026-01-01';
```

A worker that does not yet have the new key cannot read what a changed worker wrote, so change all of them together.

## When the host does not start

The store is checked before the workers start. The host stops when the namespace is empty, a key does not resolve or is
not 32 bytes, the database cannot be reached, the schema is missing, a row of the namespace does not decrypt, or another
`IOAuth2TokenStore` is registered.

## A lost refresh token

A server that replaces the refresh token at each use accepts each one once. When the replaced token cannot be saved, or
its row is deleted, the configured refresh token is used again and the server refuses it. Authorise again and set the new
refresh token in the configuration. A changed configured refresh token always wins over the kept one.

An update holds a database connection while it asks the token endpoint, for at most 30 seconds.

## Install

```bash
dotnet add package GoldBull.Connections.PostgreSQL
```
