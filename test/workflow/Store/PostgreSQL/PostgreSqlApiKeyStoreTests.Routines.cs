// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlApiKeyStoreTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_ADigestComputedWithoutThePepper_NeverValidates()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlApiKeyStore store = Store;
		string hub = UniqueHub();
		string publicId = NewPublicId();
		string chosenKey = WellFormedKey(publicId);
		byte[] input = [.. Encoding.UTF8.GetBytes(hub), 0, .. Encoding.ASCII.GetBytes(chosenKey)];

		// What a role that may call the procedure, but holds no pepper, can compute.
		foreach (byte[] forged in (byte[][])[SHA3_256.HashData(Encoding.ASCII.GetBytes(chosenKey)), SHA3_256.HashData(input)])
		{
			string forgedId = NewPublicId();
			await CallCreateProcedureAsync(hub, forgedId, forged, 1, ct).ConfigureAwait(true);

			Assert.Null(await store.ValidateKeyAsync(hub, WellFormedKey(forgedId), ct).ConfigureAwait(true));
		}

		// The control: the same call with the MAC under the pepper does validate, so the nulls above are the pepper's doing.
		await CallCreateProcedureAsync(hub, publicId, Mac(ApiKeyStoreTestPlatform.TEST_PEPPER, hub, chosenKey), 1, ct).ConfigureAwait(true);
		Assert.Equal("scope", await store.ValidateKeyAsync(hub, chosenKey, ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("abcdefgh1234", 31, (short)1)]
	[InlineData("abcdefgh1234", 33, (short)1)]
	[InlineData("abcdefgh1234", null, (short)1)]
	[InlineData("abcdefgh1234", 32, (short)0)]
	[InlineData("abcdefgh1234", 32, null)]
	[InlineData("short", 32, (short)1)]
	[InlineData("ABCDEFGH1234", 32, (short)1)]
	[InlineData(null, 32, (short)1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_RefusesAMalformedDigestVersionOrPublicId(string? publicId, int? digestLength, short? version)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		byte[]? digest = digestLength is { } length ? [.. Enumerable.Repeat((byte)0xAB, length)] : null;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => CallCreateProcedureAsync(UniqueHub(), publicId, digest, version, ct)).ConfigureAwait(true);

		Assert.Equal("22023", exception.SqlState);
		Assert.DoesNotContain("abab", exception.MessageText, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("abcdefgh1234", exception.MessageText, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_ADuplicatePublicId_Raises23505()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string publicId = NewPublicId();
		await CallCreateProcedureAsync(UniqueHub(), publicId, new byte[32], 1, ct).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => CallCreateProcedureAsync(UniqueHub(), publicId, new byte[32], 1, ct)).ConfigureAwait(true);

		Assert.Equal("23505", exception.SqlState);
		Assert.Equal("uq_api_keys_key_prefix", exception.ConstraintName);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_ATakenPublicId_IsReplacedOnceOnly(int collisions)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlApiKeyStore store = Store;
		string hub = UniqueHub();
		string name = $"collide_{Guid.NewGuid():N}";

		// A real collision cannot be arranged, so a trigger reports one for this hub's first insert or inserts.
		await ExecuteAsync(
			$$"""
			CREATE SEQUENCE public.{{name}};
			GRANT USAGE ON SEQUENCE public.{{name}} TO PUBLIC;
			CREATE FUNCTION public.{{name}}() RETURNS TRIGGER LANGUAGE plpgsql AS $BODY$
			BEGIN
				IF nextval('public.{{name}}') <= {{collisions}} THEN
					RAISE unique_violation USING CONSTRAINT = 'uq_api_keys_key_prefix';
				END IF;
				RETURN NEW;
			END
			$BODY$;
			CREATE TRIGGER {{name}} BEFORE INSERT ON workflow.api_keys
				FOR EACH ROW WHEN (NEW.hub_name = '{{hub}}') EXECUTE FUNCTION public.{{name}}();
			""",
			ct).ConfigureAwait(true);
		try
		{
			if (collisions == 1)
			{
				ApiKeyCreated created = await store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

				Assert.Equal("workflow.store", await store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
			}
			else
			{
				_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
					() => store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct)).ConfigureAwait(true);
			}

			NpgsqlCommand attempts = fixture.DataSource.CreateCommand($"SELECT last_value FROM public.{name}");
			await using (attempts.ConfigureAwait(true))
			{
				Assert.Equal(2L, await attempts.ExecuteScalarAsync(ct).ConfigureAwait(true));
			}
		}
		finally
		{
			await ExecuteAsync(
				$"DROP TRIGGER {name} ON workflow.api_keys; DROP FUNCTION public.{name}(); DROP SEQUENCE public.{name};",
				CancellationToken.None).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateFunction_MatchesOnlyThePairOfVersionAndDigest_ForItsOwnHub()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);
		byte[] mac = Mac(ApiKeyStoreTestPlatform.TEST_PEPPER, hub, created.RawKey);
		byte[] other = new byte[32];

		Assert.Equal(1L, await CountMatchesAsync(hub, created.KeyPrefix, [1], [mac], ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountMatchesAsync(hub, created.KeyPrefix, [2, 1], [other, mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(hub, created.KeyPrefix, [2], [mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(hub, created.KeyPrefix, [1, 2], [other, mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(UniqueHub(), created.KeyPrefix, [1], [mac], ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[sha256('a'), sha256('b')]")]
	[InlineData("ARRAY[]::SMALLINT[]", "ARRAY[]::BYTEA[]")]
	[InlineData("ARRAY[1,2,3,4,5]::SMALLINT[]", "array_fill(sha256('a'), ARRAY[5])")]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[substr(sha256('a'), 1, 31)]")]
	[InlineData("ARRAY[0]::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[NULL]::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[NULL]::BYTEA[]")]
	[InlineData("NULL::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[1]::SMALLINT[]", "NULL::BYTEA[]")]
	[InlineData("ARRAY[ARRAY[1]]::SMALLINT[]", "ARRAY[ARRAY[sha256('a')]]")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateFunction_RefusesMismatchedArrays(string versions, string digests)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"SELECT * FROM workflow.fn_validate_api_key('hub', 'wfk_abcdefgh1234', {versions}, {digests})", ct)).ConfigureAwait(true);

		Assert.Equal("22023", exception.SqlState);
	}

	[Theory]
	[InlineData("59 characters")]
	[InlineData("61 characters")]
	[InlineData("a trailing line feed")]
	[InlineData("an upper-case public id")]
	[InlineData("no wfk_")]
	[InlineData("padding")]
	[InlineData("a plus sign")]
	[InlineData("a slash")]
	[InlineData("a hub of 1021 bytes")]
	[InlineData("a hub of 256 characters")]
	[InlineData("a hub with a lone surrogate")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_AMalformedKey_ReturnsNullWithoutARoundTrip(string flaw)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string key = WellFormedKey("abcdefgh1234");
		(string hub, string presented) = flaw switch
		{
			"59 characters" => ("hub", key[..^1]),
			"61 characters" => ("hub", key + "A"),
			"a trailing line feed" => ("hub", key + "\n"),
			"an upper-case public id" => ("hub", WellFormedKey("ABCDEFGH1234")),
			"no wfk_" => ("hub", "abc_" + key[4..]),
			"padding" => ("hub", key[..^1] + "="),
			"a plus sign" => ("hub", key[..^1] + "+"),
			"a slash" => ("hub", key[..^1] + "/"),
			"a hub of 1021 bytes" => (new string('h', 1021), key),
			"a hub of 256 characters" => (new string('h', 256), key),
			"a hub with a lone surrogate" => ("hub-\uD800", key),
			_ => throw new ArgumentOutOfRangeException(nameof(flaw), flaw, null),
		};
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			Assert.Null(await store.ValidateKeyAsync(hub, presented, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_AHubNameOver255Characters_IsRefusedWithoutARoundTrip()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
				() => store.CreateKeyAsync(new string('h', 256), "worker-1", "workflow.store", ct)).ConfigureAwait(true);

			Assert.Equal("hubName", exception.ParamName);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task KeyRoutines_TakeNoRawKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlCommand read = fixture.DataSource.CreateCommand(
			"""
			SELECT num_nonnulls(
					to_regprocedure('workflow.sp_create_api_key(text,text,text,text,text,uuid,text,timestamptz)'),
					to_regprocedure('workflow.fn_validate_api_key(text,text,text)'))
				+ (SELECT count(*)::INTEGER
					FROM pg_proc AS p
					WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proargnames && ARRAY['p_raw_key', 'p_presented_key'])
			""");
		await using (read.ConfigureAwait(true))
		{
			Assert.Equal(0, await read.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}
}
